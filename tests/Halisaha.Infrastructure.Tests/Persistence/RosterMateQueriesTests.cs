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
