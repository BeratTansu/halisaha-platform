using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.Persistence;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Identity;

/// <summary>
/// Dilim 23a: sıfırlama token'ı gerçek UserManager ve PostgreSQL ile. Hesap varsa bilet, yoksa (ya da silinmişse) null;
/// token 30 dakika geçerli, yalnızca kendi sahibinde ve güvenlik damgası değişene kadar.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PasswordResetTokenTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly SettableClock _clock = new(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddSingleton<TimeProvider>(_clock));
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    private async Task<NewIdentityUser> CreateUserAsync(string? email = null)
    {
        var user = TestUsers.New(email);
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
            async _ => await scope.ServiceProvider.GetRequiredService<IIdentityService>().CreateUserAsync(user, TestUsers.ValidPassword),
            CancellationToken.None);
        return user;
    }

    private async Task<PasswordResetTicket?> RequestAsync(string email)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityService>().CreatePasswordResetAsync(email);
    }

    private async Task<bool> IsValidAsync(Guid userId, string token)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        return await users.VerifyUserTokenAsync(user!, PasswordResetTokenProvider.ProviderName, UserManager<ApplicationUser>.ResetPasswordTokenPurpose, token);
    }

    [Fact]
    public async Task KnownAddress_InAnyCase_GivesMertATicket()
    {
        var mert = await CreateUserAsync($"Mert.{Guid.NewGuid():N}@Test.Local");

        var ticket = await RequestAsync(mert.Email.ToLowerInvariant());

        Assert.NotNull(ticket);
        Assert.Equal((mert.UserId, mert.Email, mert.FirstName), (ticket.UserId, ticket.Email, ticket.FirstName)); // kayıttaki yazılışıyla
        Assert.True(await IsValidAsync(mert.UserId, ticket.Token));
    }

    [Fact]
    public async Task UnknownAddress_GivesNothing() =>
        Assert.Null(await RequestAsync(TestUsers.UniqueEmail()));

    [Fact]
    public async Task ADeletedAccount_GetsNoLink() // hesap silme parolayı kaldırır (AccountStore.AnonymizeAsync)
    {
        var mert = await CreateUserAsync();
        await using (var context = fixture.CreateContext())
        {
            await context.Users.Where(u => u.Id == mert.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, (string?)null));
        }

        Assert.Null(await RequestAsync(mert.Email));
    }

    [Fact]
    public async Task TheLink_WorksForThirtyMinutes_ThenNoMore()
    {
        var mert = await CreateUserAsync();
        var token = (await RequestAsync(mert.Email))!.Token;

        _clock.Now += TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1);
        Assert.True(await IsValidAsync(mert.UserId, token));

        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.False(await IsValidAsync(mert.UserId, token));
    }

    [Fact]
    public async Task ANewSecurityStamp_KillsTheOldLink() // parola değişince (sıfırlama dahil) Identity damgayı yeniler
    {
        var mert = await CreateUserAsync();
        var token = (await RequestAsync(mert.Email))!.Token;

        await using (var scope = _services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.UpdateSecurityStampAsync((await users.FindByIdAsync(mert.UserId.ToString()))!);
        }

        Assert.False(await IsValidAsync(mert.UserId, token));
    }

    [Fact]
    public async Task MertsLink_DoesNotOpenAhmetsAccount()
    {
        var mert = await CreateUserAsync();
        var ahmet = await CreateUserAsync();
        var token = (await RequestAsync(mert.Email))!.Token;

        // Damgaları farklı olduğu için bu zaten tutmazdı; aynı damga verilerek kullanıcı kontrolü tek başına sınanır.
        await using (var context = fixture.CreateContext())
        {
            var stamp = await context.Users.Where(u => u.Id == mert.UserId).Select(u => u.SecurityStamp).SingleAsync();
            await context.Users.Where(u => u.Id == ahmet.UserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, stamp));
        }

        Assert.False(await IsValidAsync(ahmet.UserId, token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("AAAA")]
    public async Task Garbage_IsJustInvalid(string token)
    {
        var mert = await CreateUserAsync();

        Assert.False(await IsValidAsync(mert.UserId, token));
    }

    [Fact]
    public async Task ACutOffLink_IsInvalid() // mail istemcisi uzun adresi bölerse
    {
        var mert = await CreateUserAsync();
        var token = (await RequestAsync(mert.Email))!.Token;

        Assert.False(await IsValidAsync(mert.UserId, token[..^5]));
    }
}
