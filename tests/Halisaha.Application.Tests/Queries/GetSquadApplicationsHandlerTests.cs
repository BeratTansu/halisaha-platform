using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Squads;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries;

/// <summary>Karar 42, Paket 3: kaptan başvuranın seviyesini ancak 3 puandan sonra ve profil gizli değilse görür.</summary>
public class GetSquadApplicationsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static SquadPersonRow Applicant(bool showsLevel) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Volkan R.", Position.Goalkeeper, null, 4, showsLevel, false, Now);

    [Fact]
    public async Task TheLevel_NeedsThreeRatings_AndAVisibleProfile()
    {
        SquadPersonRow[] rows = [Applicant(true), Applicant(true), Applicant(false)];
        var stats = new FakePlayerStatsQueries();
        foreach (var (row, ratings) in rows.Zip([3, 2, 9]))
        {
            stats.Snapshots[row.PlayerId] = new PlayerStatsSnapshot(ratings, 4, []);
        }

        var handler = new GetSquadApplicationsHandler(
            new FakeSquadQueries(new SquadApplicationsRow(
                new SquadBadge(Guid.NewGuid(), "Yurt Spor", JerseyColor.White), PositionSet.Goalkeeper | PositionSet.Forward, Now.AddDays(1), 14, rows, [])),
            stats, TimeProvider.System);
        var result = await handler.HandleAsync(new GetSquadApplicationsQuery(Guid.NewGuid(), Guid.NewGuid()), default);

        Assert.Equal([4, null, null], result.Applications.Select(a => a.Level));
        Assert.DoesNotContain(rows[2].PlayerId, stats.ReceivedIds!); // gizli profilin puanı hiç okunmaz
        Assert.Equal((4, "Goalkeeper, Forward"), (result.FreeSpots, string.Join(", ", result.Positions)));
    }
}
