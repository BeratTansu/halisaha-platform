using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26 Parti 2, "etkin profil" = silinmemiş ve askıda değil. Ahmet ile Mert aynı maçta oynamış ve arkadaş; Emre Ahmet'e istek
/// atmış. Mert ve Emre askıya alınınca Ahmet hiçbir listede ve aramada onları görmez; askı kalkınca hepsi olduğu gibi geri gelir
/// (satırlar hiç silinmedi, D3 ve D7). Her soru tek tanımı (ActivePlayerProfiles) kullanır.
/// </summary>
[Collection(PostgresCollection.Name)]
public class ActiveProfileQueriesTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);

    private sealed record World(Guid Ahmet, Guid Mert, Guid Emre, Guid MatchId, Guid LinkId, string MertsCode);

    private async Task<World> BuildAsync()
    {
        var played = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        var (ahmet, mert) = (played.OrganizerId, played.PlayerId);
        int districtId;
        await using (var context = fixture.CreateContext())
        {
            districtId = (await context.PlayerProfiles.SingleAsync(p => p.UserId == ahmet)).PreferredDistrictId;
        }

        var emre = await _graph.CreatePlayerAsync(districtId);
        var link = new FriendLink(mert, T0);
        var empty = new FriendPair(null, false, []);
        await using (var context = fixture.CreateContext())
        {
            context.AddRange(
                FriendshipPolicy.JoinByLink(new FriendLink(ahmet, T0), mert, empty, 0, 0, T0)!,
                FriendshipPolicy.Send(emre, ahmet, empty, 0, 0, 0, T0).Created!,
                link);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var code = (await reader.PlayerProfiles.SingleAsync(p => p.UserId == mert)).Code!;
        return new World(ahmet, mert, emre, played.MatchId, link.Id, code);
    }

    private async Task SetSuspendedAsync(DateTimeOffset? at, params Guid[] players)
    {
        await using var context = fixture.CreateContext();
        await context.PlayerProfiles.Where(p => players.Contains(p.UserId)).ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, at));
    }

    private sealed record Seen(
        bool HasProfile, bool FoundByCode, bool HasAssessment, bool Teammate, bool PlayedTogether, bool Suggested, bool Friend,
        bool FriendProfile, bool FriendInMatch, bool Request, int RequestBadge, bool Link, bool Locked, bool ViewerHasProfile);

    private async Task<Seen> WhatAhmetSeesAsync(World w)
    {
        await using var context = fixture.CreateContext();
        var users = new UserQueries(context);
        var friends = new FriendQueries(context);
        var teammates = new TeammateQueries(context);
        bool locked;
        await using (var lockContext = fixture.CreateContext())
        await using (var transaction = await lockContext.Database.BeginTransactionAsync())
        {
            locked = (await new FriendRepository(lockContext).LockPlayersAsync([w.Ahmet, w.Mert], CancellationToken.None)).Contains(w.Mert);
        }

        return new Seen(
            await users.HasPlayerProfileAsync(w.Mert, CancellationToken.None),
            await users.FindPlayerByCodeAsync(w.MertsCode, CancellationToken.None) is not null,
            await users.GetAssessmentAsync(w.Mert, CancellationToken.None) is not null,
            (await teammates.ListAsync(w.Ahmet, 50, CancellationToken.None)).Any(t => t.PlayerId == w.Mert),
            await teammates.PlayedTogetherAsync(w.Ahmet, w.Mert, CancellationToken.None),
            (await new SuggestionQueries(context).GetPlayersAsync([w.Mert], 5, CancellationToken.None)).Count == 1,
            (await friends.ListAsync(w.Ahmet, CancellationToken.None)).Any(f => f.UserId == w.Mert),
            await friends.GetProfileAsync(w.Ahmet, w.Mert, CancellationToken.None) is not null,
            (await friends.FriendsInMatchesAsync(w.Ahmet, [w.MatchId], CancellationToken.None)).ContainsKey(w.MatchId),
            (await friends.ListRequestsAsync(w.Ahmet, CancellationToken.None)).Any(r => r.Request.SenderId == w.Emre),
            await friends.CountOpenIncomingRequestsAsync(w.Ahmet, T0.AddDays(-1), CancellationToken.None),
            await friends.GetLinkAsync(w.LinkId, CancellationToken.None) is not null,
            locked,
            (await new MatchQueries(context).GetAsync(w.MatchId, w.Mert, CancellationToken.None))!.ViewerHasProfile);
    }

    private static readonly Seen Everything = new(true, true, true, true, true, true, true, true, true, true, 1, true, true, true);
    private static readonly Seen Nothing = new(false, false, false, false, false, false, false, false, false, false, 0, false, false, false);

    [Fact]
    public async Task SuspendedPlayers_DisappearFromEveryListAndSearch_AndComeBackWhenLifted()
    {
        var world = await BuildAsync();
        Assert.Equal(Everything, await WhatAhmetSeesAsync(world));

        await SetSuspendedAsync(T0, world.Mert, world.Emre);
        Assert.Equal(Nothing, await WhatAhmetSeesAsync(world));

        await SetSuspendedAsync(null, world.Mert, world.Emre);
        Assert.Equal(Everything, await WhatAhmetSeesAsync(world));
    }

    [Fact]
    public async Task TheFriendshipAndTheRequest_StayInTheTables_WhileSuspended()
    {
        var world = await BuildAsync();
        await SetSuspendedAsync(T0, world.Mert, world.Emre);

        await using var context = fixture.CreateContext();
        var (a, b) = Friendship.Order(world.Ahmet, world.Mert);
        Assert.True(await context.Friendships.AnyAsync(f => f.UserAId == a && f.UserBId == b));
        Assert.True(await context.FriendRequests.AnyAsync(r => r.SenderId == world.Emre && r.RecipientId == world.Ahmet));
        Assert.True(await context.FriendLinks.AnyAsync(l => l.Id == world.LinkId && l.RevokedAt == null));
    }

    [Fact]
    public async Task IsSuspended_IsTrueOnlyWhileSuspended_AndFalseForAnAdmin()
    {
        var world = await BuildAsync();
        await using var context = fixture.CreateContext();
        var users = new UserQueries(context);

        Assert.False(await users.IsSuspendedAsync(world.Mert, CancellationToken.None));
        await SetSuspendedAsync(T0, world.Mert);
        Assert.True(await users.IsSuspendedAsync(world.Mert, CancellationToken.None));
        Assert.False(await users.IsSuspendedAsync(world.Emre, CancellationToken.None));
        Assert.False(await users.IsSuspendedAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task ActivePlayerProfiles_IsOneExpression_InsideTheQuery()
    {
        await using var context = fixture.CreateContext();
        var sql = context.Users.Where(u => context.ActivePlayerProfiles.Any(p => p.UserId == u.Id)).ToQueryString();

        Assert.Contains("\"DeletedAt\" IS NULL", sql, StringComparison.Ordinal);
        Assert.Contains("\"SuspendedAt\" IS NULL", sql, StringComparison.Ordinal);
    }
}
