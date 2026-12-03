using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Aynı token'la aynı anda iki yenileme (Dilim 11, karar 3B: sunucu katı). Birincisi commit etmeden bekletilir, yarış
/// şansa bırakılmaz. Kilit varsa ikincisi bekler, birincinin tükettiği token'ı görür ve aileyi iptal eder. Kilit
/// olmasaydı ikisi de token'ı "tüketilmemiş" görür, aile iki dala ayrılır ve tekrar kullanım hiç fark edilmezdi
/// (sabotajla gösterildi). Aynı tablo satırı için unique index burada yardım etmez: iki yeni token farklı özet taşır.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RefreshTokenConcurrencyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task TwoRefreshesWithTheSameToken_TheSecondWaits_SeesItConsumed_AndRevokesTheFamily()
    {
        var ahmet = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());
        var issued = await InTransactionAsync((store, ct) => store.StartSessionAsync(ahmet, ct));

        var firstRotated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // 1. sekme: yeniler, commit etmeden durur.
        var first = Task.Run(() => InTransactionAsync(async (store, ct) =>
        {
            var rotation = await store.RotateAsync(issued.Value, ct);
            firstRotated.SetResult();
            await releaseFirst.Task;
            return rotation;
        }));
        await firstRotated.Task;

        // 2. sekme: aynı anda aynı token'la.
        var second = Task.Run(() => InTransactionAsync((store, ct) => store.RotateAsync(issued.Value, ct)));

        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(second.IsCompleted, "the second refresh must wait for the first one's lock");

        releaseFirst.SetResult();
        var winner = await first;
        var loser = await second;

        Assert.Equal(RefreshTokenRotationStatus.Rotated, winner.Status);
        Assert.Equal(RefreshTokenRotationStatus.Reused, loser.Status);
        // Kazananın yeni token'ı da artık geçersiz: aile iptal.
        Assert.Equal(RefreshTokenRotationStatus.Revoked, (await InTransactionAsync((store, ct) => store.RotateAsync(winner.Token!.Value, ct))).Status);

        await using var context = fixture.CreateContext();
        var familyId = await context.Set<RefreshTokenFamily>().Where(f => f.UserId == ahmet).Select(f => f.Id).SingleAsync();
        Assert.Equal(2, await context.Set<RefreshToken>().CountAsync(t => t.FamilyId == familyId)); // dal yok: ilk + kazananınki
    }

    private async Task<T> InTransactionAsync<T>(Func<IRefreshTokenStore, CancellationToken, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var store = scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>();
        T result = default!;
        await unitOfWork.ExecuteInTransactionAsync(async ct => result = await work(store, ct), CancellationToken.None);
        return result;
    }
}
