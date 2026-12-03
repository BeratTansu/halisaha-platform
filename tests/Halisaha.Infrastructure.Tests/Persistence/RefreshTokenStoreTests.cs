using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Oturum deposu gerçek PostgreSQL'de (Dilim 11): yalnızca özet saklanır, yenileme zinciri, tekrar kullanımda ailenin
/// iptalinin commit'le kalıcı olması, çıkış, eski ailelerin temizliği ve kullanıcı silinince oturumların gitmesi.
/// Her işlem uygulamadaki gibi UnitOfWork transaction'ında çalışır.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RefreshTokenStoreTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly SettableClock _clock = new(TestClock.Now);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddSingleton<TimeProvider>(_clock));
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task StartSession_StoresOnlyTheHash_AndEndsAfterTheConfiguredLifetime()
    {
        var ahmet = await CreateUserAsync();

        var issued = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        Assert.Equal(TestClock.Now.AddDays(30), issued.ExpiresAt); // varsayılan 30 gün (karar 2A)
        await using var context = fixture.CreateContext();
        var family = await context.Set<RefreshTokenFamily>().SingleAsync(f => f.UserId == ahmet);
        var token = await context.Set<RefreshToken>().SingleAsync(t => t.FamilyId == family.Id);
        Assert.Equal(issued.ExpiresAt, family.ExpiresAt);
        Assert.Equal(RefreshTokenSecret.Hash(issued.Value), token.TokenHash);
        Assert.NotEqual(System.Text.Encoding.UTF8.GetBytes(issued.Value), token.TokenHash);
        Assert.Null(token.ConsumedAt);
    }

    [Fact]
    public async Task Rotate_ValidToken_ConsumesIt_AndTheNewTokenRotatesAgain_WithinTheSameFamily()
    {
        var ahmet = await CreateUserAsync();
        var first = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        _clock.Now = TestClock.Now.AddMinutes(15);
        var second = await RotateAsync(first.Value);
        _clock.Now = TestClock.Now.AddMinutes(30);
        var third = await RotateAsync(second.Token!.Value);

        Assert.Equal(RefreshTokenRotationStatus.Rotated, second.Status);
        Assert.Equal(ahmet, second.UserId);
        Assert.Equal(RefreshTokenRotationStatus.Rotated, third.Status);
        // Mutlak ömür: yenileme bitiş anını kaydırmaz.
        Assert.Equal(first.ExpiresAt, second.Token.ExpiresAt);
        Assert.Equal(first.ExpiresAt, third.Token!.ExpiresAt);

        await using var context = fixture.CreateContext();
        var familyId = await context.Set<RefreshTokenFamily>().Where(f => f.UserId == ahmet).Select(f => f.Id).SingleAsync();
        var tokens = await context.Set<RefreshToken>()
            .Where(t => t.FamilyId == familyId)
            .OrderBy(t => t.CreatedAt)
            .ToListAsync();
        Assert.Equal(3, tokens.Count);
        Assert.Equal([TestClock.Now.AddMinutes(15), TestClock.Now.AddMinutes(30), null], tokens.Select(t => t.ConsumedAt));
    }

    [Fact]
    public async Task Rotate_UnknownToken_IsUnknown()
    {
        var rotation = await RotateAsync(RefreshTokenSecret.Generate());

        Assert.Equal(RefreshTokenRotationStatus.Unknown, rotation.Status);
        Assert.Null(rotation.Token);
    }

    [Fact]
    public async Task Rotate_ConsumedToken_IsReused_TheRevocationIsCommitted_AndTheLatestTokenStopsWorking()
    {
        // Ahmet yeniledi; eski token'ın bir kopyası (hırsız) sonra geliyor.
        var ahmet = await CreateUserAsync();
        var first = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));
        var latest = await RotateAsync(first.Value);

        _clock.Now = TestClock.Now.AddMinutes(5);
        var reuse = await RotateAsync(first.Value);
        var afterReuse = await RotateAsync(latest.Token!.Value);

        Assert.Equal(RefreshTokenRotationStatus.Reused, reuse.Status);
        Assert.Equal(RefreshTokenRotationStatus.Revoked, afterReuse.Status);
        await using var context = fixture.CreateContext();
        var family = await context.Set<RefreshTokenFamily>().SingleAsync(f => f.UserId == ahmet);
        Assert.Equal(TestClock.Now.AddMinutes(5), family.RevokedAt);
        Assert.Equal(RefreshTokenRevocation.Reuse, family.RevocationReason);
    }

    [Fact]
    public async Task Rotate_AtTheEndOfTheSession_IsExpired_AndConsumesNothing()
    {
        var ahmet = await CreateUserAsync();
        var issued = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        _clock.Now = issued.ExpiresAt;
        var rotation = await RotateAsync(issued.Value);

        Assert.Equal(RefreshTokenRotationStatus.Expired, rotation.Status);
        await using var context = fixture.CreateContext();
        Assert.Null(await context.Set<RefreshToken>().Where(t => t.TokenHash == RefreshTokenSecret.Hash(issued.Value)).Select(t => t.ConsumedAt).SingleAsync());
    }

    [Fact]
    public async Task EndSession_RevokesTheFamily_AndItsTokenNoLongerRotates()
    {
        var ahmet = await CreateUserAsync();
        var issued = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        await InTransactionAsync(async (store, ct) => { await store.EndSessionAsync(issued.Value, ct); return 0; });
        var rotation = await RotateAsync(issued.Value);

        Assert.Equal(RefreshTokenRotationStatus.Revoked, rotation.Status);
        await using var context = fixture.CreateContext();
        Assert.Equal(RefreshTokenRevocation.Logout, (await context.Set<RefreshTokenFamily>().SingleAsync(f => f.UserId == ahmet)).RevocationReason);
    }

    [Fact]
    public async Task EndSession_UnknownToken_DoesNothing()
    {
        await InTransactionAsync(async (store, ct) => { await store.EndSessionAsync(RefreshTokenSecret.Generate(), ct); return 0; });
    }

    [Fact]
    public async Task StartSession_DeletesOnlyThisUsersExpiredAndRevokedFamilies()
    {
        var ahmet = await CreateUserAsync();
        var mert = await CreateUserAsync();
        var expired = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));
        var mertsExpired = await InTransactionAsync((store, ct) => store.StartSessionAsync(mert, ct));
        _clock.Now = TestClock.Now.AddDays(20);
        var revoked = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));
        await InTransactionAsync(async (store, ct) => { await store.EndSessionAsync(revoked.Value, ct); return 0; });
        var active = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        // 31. gün: ilk aile bitti, ikincisi çıkışla iptal, üçüncüsü hâlâ geçerli.
        _clock.Now = TestClock.Now.AddDays(31);
        await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        Assert.Equal(RefreshTokenRotationStatus.Unknown, (await RotateAsync(expired.Value)).Status);
        Assert.Equal(RefreshTokenRotationStatus.Unknown, (await RotateAsync(revoked.Value)).Status);
        Assert.Equal(RefreshTokenRotationStatus.Rotated, (await RotateAsync(active.Value)).Status);
        // Mert'in bitmiş ailesi onun girişini bekler; Ahmet'in girişi ona dokunmaz.
        Assert.Equal(RefreshTokenRotationStatus.Expired, (await RotateAsync(mertsExpired.Value)).Status);
        await using var context = fixture.CreateContext();
        Assert.Equal(2, await context.Set<RefreshTokenFamily>().CountAsync(f => f.UserId == ahmet));
    }

    [Fact]
    public async Task DeletingTheUser_DeletesTheirSessions()
    {
        var ahmet = await CreateUserAsync();
        await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        await using (var context = fixture.CreateContext())
        {
            context.PlayerProfiles.Remove(await context.PlayerProfiles.SingleAsync(p => p.UserId == ahmet));
            context.Users.Remove(await context.Users.SingleAsync(u => u.Id == ahmet));
            await context.SaveChangesAsync();
        }

        await using var check = fixture.CreateContext();
        Assert.False(await check.Set<RefreshTokenFamily>().AnyAsync(f => f.UserId == ahmet));
    }

    [Fact]
    public async Task EveryMethod_OutsideATransaction_Throws()
    {
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.StartSessionAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RotateAsync("x", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.EndSessionAsync("x", CancellationToken.None));
    }

    [Fact]
    public async Task Rotate_AfterAnotherReadInTheSameUnitOfWork_Throws()
    {
        var ahmet = await CreateUserAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => InTransactionAsync(async (store, ct, context) =>
        {
            await context.Users.SingleAsync(u => u.Id == ahmet, ct); // izlenen bir nesne: kilitten önce okunmuş
            return await store.RotateAsync("x", ct);
        }));
    }

    [Fact]
    public async Task StartSession_UsesTheConfiguredLifetime()
    {
        await using var services = InfrastructureServices.Build(fixture, s =>
        {
            s.AddSingleton<TimeProvider>(_clock);
            s.Configure<RefreshTokenOptions>(o => o.SessionLifetimeDays = 7);
        });
        var ahmet = await CreateUserAsync();

        await using var scope = services.CreateAsyncScope();
        IssuedRefreshToken issued = null!;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            async ct => issued = await scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>().StartSessionAsync(ahmet, ct),
            CancellationToken.None);

        Assert.Equal(TestClock.Now.AddDays(7), issued.ExpiresAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(91)]
    public async Task SessionLifetime_OutsideOneToNinetyDays_IsRejected(int days)
    {
        await using var services = InfrastructureServices.Build(fixture, s => s.Configure<RefreshTokenOptions>(o => o.SessionLifetimeDays = days));

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<RefreshTokenOptions>>().Value);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(90)]
    public async Task SessionLifetime_AtTheLimits_IsAccepted(int days)
    {
        await using var services = InfrastructureServices.Build(fixture, s => s.Configure<RefreshTokenOptions>(o => o.SessionLifetimeDays = days));

        Assert.Equal(days, services.GetRequiredService<IOptions<RefreshTokenOptions>>().Value.SessionLifetimeDays);
    }

    private async Task<Guid> CreateUserAsync() => await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());

    private Task<RefreshTokenRotation> RotateAsync(string token) =>
        InTransactionAsync((store, ct) => store.RotateAsync(token, ct));

    private Task<T> InTransactionAsync<T>(Func<IRefreshTokenStore, CancellationToken, Task<T>> work) =>
        InTransactionAsync((store, ct, _) => work(store, ct));

    private async Task<T> InTransactionAsync<T>(
        Func<IRefreshTokenStore, CancellationToken, HalisahaDbContext, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var store = scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
        var context = scope.ServiceProvider.GetRequiredService<HalisahaDbContext>();
        T result = default!;
        await unitOfWork.ExecuteInTransactionAsync(async ct => result = await work(store, ct, context), CancellationToken.None);
        return result;
    }
}

/// <summary>Testin ilerlettiği saat: oturumun ömrünü günlerce beklemeden denemek için.</summary>
public sealed class SettableClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}
