using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26 Parti 2, kadro kartının sorusu gerçek PostgreSQL'de: katılım bu maçın mı ve soran da kadroda mı. Ahmet (organizatör) ile Mert
/// aynı maçta; Emre başka bir maçta.
/// </summary>
[Collection(PostgresCollection.Name)]
public class RosterMateQueriesTests(PostgresFixture fixture)
{
    private readonly GraphBuilder _graph = new(fixture);

    [Fact]
    public async Task TheRoster_GivesTheCardItsSpot_FriendAndRequestState_OnlyToRosterMembers()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        var (ahmet, mert) = (scenario.OrganizerId, scenario.PlayerId);
        Guid emre, outsider;
        await using (var context = fixture.CreateContext())
        {
            var districtId = (await context.PlayerProfiles.SingleAsync(p => p.UserId == ahmet)).PreferredDistrictId;
            (emre, outsider) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        }

        var empty = new FriendPair(null, false, []);
        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, scenario.MatchId);
            foreach (var (player, minute) in new[] { (mert, 1), (emre, 2) })
            {
                var request = RequestPolicy.Apply(match, player, [], TestClock.Now);
                context.MatchRequests.Add(request);
                RequestPolicy.Accept(match, request, ahmet, TestClock.Now.AddMinutes(minute));
            }

            context.AddRange(
                FriendshipPolicy.JoinByLink(new FriendLink(mert, TestClock.Now), ahmet, empty, 0, 0, TestClock.Now)!,
                FriendshipPolicy.Send(ahmet, emre, empty, 0, 0, 0, TestClock.Now).Created!);
            await context.SaveChangesAsync();
        }

        Dictionary<Guid, Guid> spots;
        await using (var context = fixture.CreateContext())
        {
            spots = (await GraphBuilder.LoadMatchWithRosterAsync(context, scenario.MatchId)).Participations.ToDictionary(p => p.PlayerId, p => p.Id);
        }

        async Task<List<(Guid? Spot, Guid? Friend, bool Sent)>> CardsAsync(Guid viewer)
        {
            await using var reader = fixture.CreateContext();
            var roster = await new MatchQueries(reader).GetRosterAsync(scenario.MatchId, viewer, TestClock.Now, CancellationToken.None);
            return [.. roster!.Players.Select(p => (p.ParticipationId, p.FriendId, p.FriendRequestSent))];
        }

        // Sıra: organizatör (Ahmet), sonra katılma sırası (Mert, Emre).
        Assert.Equal([(null, null, false), (spots[mert], mert, false), (spots[emre], null, true)], await CardsAsync(ahmet));
        Assert.Equal([(spots[ahmet], ahmet, false), (null, null, false), (spots[emre], null, false)], await CardsAsync(mert));
        Assert.All(await CardsAsync(outsider), card => Assert.Equal((null, null, false), card));

        await using (var context = fixture.CreateContext())
        {
            await context.PlayerProfiles.Where(p => p.UserId == mert).ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, TestClock.Now));
        }

        Assert.Equal((spots[mert], (Guid?)null), (await CardsAsync(ahmet))[1] is var row ? (row.Spot, row.Friend) : default);
    }

    [Fact]
    public async Task ASpot_IsResolved_OnlyForSomeoneOnTheSameRoster()
    {
        var played = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        var other = await _graph.CreateOpenMatchWithOutsiderAsync();
        Guid mertsSpot, othersSpot;
        await using (var context = fixture.CreateContext())
        {
            mertsSpot = (await GraphBuilder.LoadMatchWithRosterAsync(context, played.MatchId)).Participations.Single(p => p.PlayerId == played.PlayerId).Id;
            othersSpot = (await GraphBuilder.LoadMatchWithRosterAsync(context, other.MatchId)).Participations.Single().Id;
        }

        await using var reader = fixture.CreateContext();
        var queries = new MatchQueries(reader);
        var mate = await queries.FindRosterMateAsync(played.MatchId, mertsSpot, played.OrganizerId, CancellationToken.None);

        Assert.Equal((played.PlayerId, "Test O."), (mate!.PlayerId, mate.DisplayName));
        Assert.Null(await queries.FindRosterMateAsync(played.MatchId, mertsSpot, other.OrganizerId, CancellationToken.None)); // kadroda değil
        Assert.Null(await queries.FindRosterMateAsync(played.MatchId, othersSpot, played.OrganizerId, CancellationToken.None)); // başka maçın katılımı
        Assert.Null(await queries.FindRosterMateAsync(other.MatchId, mertsSpot, other.OrganizerId, CancellationToken.None));
    }
}
