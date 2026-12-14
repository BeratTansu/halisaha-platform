using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26, FriendRepository: çift kilidi yalnızca transaction'da ve ilk okuma olarak; silinmiş profil kilitlenir ama dönmez;
/// çiftin durumu iki yönü birden okur; saatlik sayım gönderenin son saatini sayar.
/// </summary>
[Collection(PostgresCollection.Name)]
public class FriendRepositoryTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);
    private readonly ListLogger<UnitOfWork> _logger = new();

    [Fact]
    public async Task Lock_OutsideATransaction_OrAfterARead_IsABug()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);

        await using var context = fixture.CreateContext();
        var repository = new FriendRepository(context);
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.LockPlayersAsync([ahmet], CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => new UnitOfWork(context, _logger).ExecuteInTransactionAsync(async ct =>
        {
            await context.PlayerProfiles.FirstAsync(p => p.UserId == ahmet, ct);
            await repository.LockPlayersAsync([ahmet], ct);
        }, CancellationToken.None));
    }

    [Fact]
    public async Task Lock_ReturnsLivePlayersOnly()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        await using (var context = fixture.CreateContext())
        {
            (await context.PlayerProfiles.SingleAsync(p => p.UserId == mert)).MarkDeleted(T0);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        IReadOnlySet<Guid>? locked = null;
        await new UnitOfWork(reader, _logger).ExecuteInTransactionAsync(async ct =>
            locked = await new FriendRepository(reader).LockPlayersAsync([mert, ahmet, Guid.NewGuid()], ct), CancellationToken.None);

        Assert.Equal([ahmet], locked!);
    }

    [Fact]
    public async Task Pair_ReadsBothDirections_AndCountsTheSendersLastHour()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var emre = await _graph.CreatePlayerAsync(districtId);
        var empty = new FriendPair(null, false, []);
        await using (var context = fixture.CreateContext())
        {
            context.AddRange(
                FriendshipPolicy.Send(ahmet, mert, empty, 0, 0, 0, T0.AddHours(-2)).Created!,
                FriendshipPolicy.Send(mert, ahmet, empty, 0, 0, 0, T0).Created!,
                FriendshipPolicy.Send(ahmet, emre, empty, 0, 0, 0, T0.AddMinutes(-30)).Created!);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var repository = new FriendRepository(reader);
        var pair = await repository.GetPairAsync(mert, ahmet, CancellationToken.None);

        Assert.Equal(2, pair.Requests.Count);
        Assert.Null(pair.Friendship);
        Assert.False(pair.Blocked);
        Assert.Equal(1, await repository.CountRequestsSentSinceAsync(ahmet, T0.AddHours(-1), CancellationToken.None));
    }
}
