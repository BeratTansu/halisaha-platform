using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>Dilim 16: organizatörün düzeni (diziliş metni, takım, hat, hattaki sıra) yazılır ve aynen okunur.</summary>
[Collection(PostgresCollection.Name)]
public class LineupPersistenceTests(PostgresFixture fixture)
{
    private readonly GraphBuilder _graph = new(fixture);

    [Fact]
    public async Task AnArrangedLineup_RoundTrips_AndResetClearsIt()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var organizerId = await _graph.CreatePlayerAsync(districtId);
        var matchId = await _graph.CreateOpenMatchAsync(organizerId, venueId); // 5'e 5

        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            match.ArrangeLineup(organizerId, new LineupPlan(new Formation(1, 2, 1), new Formation(2, 1, 1),
                [new LineupPlacement(organizerId, Team.B, Position.Midfielder, 0)]), TestClock.Now);
            await context.SaveChangesAsync();
        }

        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            Assert.Equal((new Formation(1, 2, 1), new Formation(2, 1, 1)), (match.FormationA, match.FormationB));
            var organizer = Assert.Single(match.Participations);
            Assert.Equal((Team.B, Position.Midfielder, 0), (organizer.Team!.Value, organizer.Line!.Value, organizer.SlotOrder!.Value));

            match.ResetLineup(organizerId, TestClock.Now);
            await context.SaveChangesAsync();
        }

        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            Assert.Equal(((Formation?)null, (Formation?)null), (match.FormationA, match.FormationB));
            Assert.Null(Assert.Single(match.Participations).Line);
        }
    }
}
