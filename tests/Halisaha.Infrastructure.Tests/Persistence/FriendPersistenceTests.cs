using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26, arkadaşlık tabloları gerçek PostgreSQL'de: istekle bildirimi aynı SaveChanges'ta (maçsız), çiftin tek arkadaşlığı
/// (sıra CHECK'i ve birincil anahtar), bir yönde tek açık istek, kişi başına tek etkin bağlantı, hesap silinince hepsinin gitmesi.
/// </summary>
[Collection(PostgresCollection.Name)]
public class FriendPersistenceTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);
    private readonly ListLogger<UnitOfWork> _logger = new();

    private async Task<(Guid Ahmet, Guid Mert)> TwoPlayersAsync()
    {
        var districtId = await _graph.CreateDistrictAsync();
        return (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
    }

    private static FriendPair Empty => new(null, false, []);

    private async Task SaveAsync(params object[] entities)
    {
        await using var context = fixture.CreateContext();
        context.AddRange(entities);
        await context.SaveChangesAsync();
    }

    private async Task<DomainException> SaveInUnitOfWorkFailsAsync(object entity)
    {
        await using var context = fixture.CreateContext();
        return await Assert.ThrowsAsync<DomainException>(() => new UnitOfWork(context, _logger).ExecuteInTransactionAsync(_ =>
        {
            context.Add(entity);
            return Task.CompletedTask;
        }, CancellationToken.None));
    }

    [Fact]
    public async Task ARequest_IsSavedWithItsNotification_WhichHasNoMatch_AndListsWithTheActorId()
    {
        var (ahmet, mert) = await TwoPlayersAsync();

        await SaveAsync(FriendshipPolicy.Send(ahmet, mert, Empty, 0, 0, 0, T0).Created!);

        await using var context = fixture.CreateContext();
        var notification = await context.Notifications.SingleAsync(n => n.RecipientUserId == mert);
        Assert.Equal((NotificationType.FriendRequestReceived, (Guid?)null, (Guid?)ahmet), (notification.Type, notification.MatchId, notification.ActorUserId));

        var listed = Assert.Single(await new NotificationStore(context).ListAsync(mert, T0.AddDays(-1), 50, CancellationToken.None));
        Assert.Equal((NotificationType.FriendRequestReceived, (Guid?)null, (DateTimeOffset?)null, (string?)null, "Test O.", (Guid?)ahmet),
            (listed.Type, listed.MatchId, listed.MatchStartsAt, listed.VenueName, listed.ActorName, listed.ActorId));
    }

    [Fact]
    public async Task MatchNotifications_StillHideTheActorId()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var matchId = await _graph.CreateOpenMatchAsync(ahmet, await _graph.CreateVenueAsync(districtId));
        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            context.MatchRequests.Add(RequestPolicy.Apply(match, mert, [], T0));
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var listed = Assert.Single(await new NotificationStore(reader).ListAsync(ahmet, T0.AddDays(-1), 50, CancellationToken.None));
        Assert.Equal(((Guid?)matchId, (Guid?)null), (listed.MatchId, listed.ActorId));
        Assert.NotNull(listed.VenueName);
    }

    [Fact]
    public async Task AFriendship_IsOneRow_TheSecondIsAlreadyFriends()
    {
        var (ahmet, mert) = await TwoPlayersAsync();
        await SaveAsync(FriendshipPolicy.JoinByLink(new FriendLink(ahmet, T0), mert, Empty, 0, 0, T0)!);

        // Bağlantı satırı yok sayılır: yalnızca arkadaşlık eklenir (aynı çift, ters yönden).
        var second = FriendshipPolicy.JoinByLink(new FriendLink(mert, T0), ahmet, Empty, 0, 0, T0)!;
        Assert.Equal("friend.already_friends", (await SaveInUnitOfWorkFailsAsync(second)).Code);

        await using var context = fixture.CreateContext();
        Assert.Equal(1, await context.Friendships.CountAsync(f => f.UserAId == ahmet || f.UserBId == ahmet));
    }

    [Fact]
    public async Task TheDatabaseRefuses_AReversedPair()
    {
        var (ahmet, mert) = await TwoPlayersAsync();
        var (low, high) = Friendship.Order(ahmet, mert);

        await using var context = fixture.CreateContext();
        var error = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO \"Friendships\" (\"UserAId\", \"UserBId\", \"Source\", \"CreatedAt\") VALUES ({high}, {low}, 1, {T0})"));
        Assert.Equal((PostgresErrorCodes.CheckViolation, "CK_Friendships_Ordered"), (error.SqlState, error.ConstraintName));
    }

    [Fact]
    public async Task OneOpenRequestPerDirection_ARejectedOneLeavesRoom()
    {
        var (ahmet, mert) = await TwoPlayersAsync();
        var first = FriendshipPolicy.Send(ahmet, mert, Empty, 0, 0, 0, T0).Created!;
        await SaveAsync(first);

        Assert.Equal("friend.request_pending",
            (await SaveInUnitOfWorkFailsAsync(FriendshipPolicy.Send(ahmet, mert, Empty, 0, 0, 0, T0).Created!)).Code);

        // Ters yön ayrı: Mert'in Ahmet'e isteği aynı index'e takılmaz.
        await SaveAsync(FriendshipPolicy.Send(mert, ahmet, Empty, 0, 0, 0, T0).Created!);

        await using (var context = fixture.CreateContext())
        {
            var stored = await context.FriendRequests.SingleAsync(r => r.Id == first.Id);
            FriendshipPolicy.Reject(stored, mert, T0.AddHours(1));
            await context.SaveChangesAsync();
        }

        await SaveAsync(FriendshipPolicy.Send(ahmet, mert, Empty, 0, 0, 0, T0.AddDays(31)).Created!);
        await using var reader = fixture.CreateContext();
        Assert.Equal(2, await reader.FriendRequests.CountAsync(r => r.SenderId == ahmet));
    }

    [Fact]
    public async Task OneActiveLinkPerOwner()
    {
        var (ahmet, _) = await TwoPlayersAsync();
        var first = new FriendLink(ahmet, T0);
        await SaveAsync(first);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(new FriendLink(ahmet, T0)));
        Assert.Equal("IX_FriendLinks_OwnerId_Active", ((PostgresException)error.InnerException!).ConstraintName);

        await using (var context = fixture.CreateContext())
        {
            (await context.FriendLinks.SingleAsync(l => l.Id == first.Id)).Revoke(T0);
            context.FriendLinks.Add(new FriendLink(ahmet, T0));
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        Assert.Equal(2, await reader.FriendLinks.CountAsync(l => l.OwnerId == ahmet));
    }

    [Fact]
    public async Task DeletingAnAccount_RemovesItsFriendships_RequestsBothWays_Link_AndBlocksBothWays()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var emre = await _graph.CreatePlayerAsync(districtId);
        var can = await _graph.CreatePlayerAsync(districtId);
        await SaveAsync(
            FriendshipPolicy.JoinByLink(new FriendLink(emre, T0), mert, Empty, 0, 0, T0)!,
            FriendshipPolicy.Send(mert, ahmet, Empty, 0, 0, 0, T0).Created!,
            FriendshipPolicy.Send(can, mert, Empty, 0, 0, 0, T0).Created!,
            new FriendLink(mert, T0),
            // Başkalarının satırları kalır.
            FriendshipPolicy.JoinByLink(new FriendLink(ahmet, T0), emre, Empty, 0, 0, T0)!);
        await BlockAsync(mert, can);
        await BlockAsync(ahmet, mert);
        await BlockAsync(ahmet, can);

        await using (var context = fixture.CreateContext())
        {
            Assert.True(await new AccountStore(context).AnonymizeAsync(mert, CancellationToken.None));
        }

        await using var reader = fixture.CreateContext();
        Assert.False(await reader.Friendships.AnyAsync(f => f.UserAId == mert || f.UserBId == mert));
        Assert.False(await reader.FriendRequests.AnyAsync(r => r.SenderId == mert || r.RecipientId == mert));
        Assert.False(await reader.FriendLinks.AnyAsync(l => l.OwnerId == mert));
        Assert.False(await reader.UserBlocks.AnyAsync(b => b.BlockerId == mert || b.BlockedId == mert));
        Assert.True(await reader.Friendships.AnyAsync(f => f.UserAId == emre || f.UserBId == emre));
        Assert.True(await reader.UserBlocks.AnyAsync(b => b.BlockerId == ahmet && b.BlockedId == can));
    }

    // Engel kuralları Dilim 26'nın engelleme commit'inde; tablo burada doğrudan doldurulur.
    private async Task BlockAsync(Guid blocker, Guid blocked)
    {
        await using var context = fixture.CreateContext();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({blocker}, {blocked}, {T0})");
    }
}
