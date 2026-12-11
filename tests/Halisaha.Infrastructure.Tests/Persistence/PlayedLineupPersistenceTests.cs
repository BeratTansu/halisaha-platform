using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 22 (N22-1): oynanan kadro (fotoğraf) yazılır ve aynen okunur; tamamlanmış maçın kadrosu organizatörün planını değil
/// fotoğrafı gösterir; tamamlamanın istediği pozisyonlar tek sorguda gelir.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PlayedLineupPersistenceTests(PostgresFixture fixture) : IAsyncLifetime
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
    public async Task ThePhoto_RoundTrips_AndTheCompletedRosterShowsIt_NotThePlan()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();

        // Organizatör maçtan sonra düzeltir: oyuncuyu B'nin defansına alır. Plan (Team/Line) dokunulmadan kalır.
        Formation formationB;
        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, scenario.MatchId);
            Assert.Equal(PlayedLineupSource.Plan, match.PlayedLineupSource);
            formationB = match.PlayedFormationB!;
            var organizer = match.ParticipationOf(scenario.OrganizerId)!;
            match.ConfirmPlayedLineup(scenario.OrganizerId, new LineupPlan(match.PlayedFormationA, formationB,
                [new LineupPlacement(scenario.OrganizerId, organizer.PlayedTeam!.Value, organizer.PlayedLine!.Value, organizer.PlayedOrder!.Value),
                 new LineupPlacement(scenario.PlayerId, Team.B, Position.Defender, 1)]), TestClock.CompletedAt);
            await context.SaveChangesAsync();
        }

        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, scenario.MatchId);
            var player = match.ParticipationOf(scenario.PlayerId)!;
            Assert.Equal(PlayedLineupSource.OrganizerConfirmed, match.PlayedLineupSource);
            Assert.Equal((Team.B, Position.Defender, 1), (player.PlayedTeam!.Value, player.PlayedLine!.Value, player.PlayedOrder!.Value));
            Assert.Null(player.Team);
            Assert.Equal(formationB, match.PlayedFormationB);
        }

        using var scope = _services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IMatchQueries>();
        var roster = await queries.GetRosterAsync(scenario.MatchId, scenario.PlayerId, TestClock.CompletedAt, CancellationToken.None);

        Assert.NotNull(roster);
        Assert.Equal(PlayedLineupSource.OrganizerConfirmed, roster.PlayedLineup);
        var row = Assert.Single(roster.Players, p => p.IsMe);
        Assert.Equal((Team.B, Position.Defender, 1), (row.Team!.Value, row.Line!.Value, row.Order!.Value));
        Assert.Equal(formationB, roster.FormationB);
    }

    [Fact]
    public async Task AnOpenMatchsRoster_StillShowsThePlan_WithNoPhoto()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();

        using var scope = _services.CreateScope();
        var roster = await scope.ServiceProvider.GetRequiredService<IMatchQueries>()
            .GetRosterAsync(scenario.MatchId, scenario.OrganizerId, TestClock.Now, CancellationToken.None);

        Assert.Null(roster!.PlayedLineup);
        Assert.Null(Assert.Single(roster.Players).Team);
    }

    [Fact]
    public async Task PreferredPositions_OfEveryoneOnTheRoster_OrEmptyForAnUnknownMatch()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();

        using var scope = _services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IMatchQueries>();
        var positions = await queries.GetPreferredPositionsAsync(scenario.MatchId, CancellationToken.None);
        var none = await queries.GetPreferredPositionsAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(
            new Dictionary<Guid, Position> { [scenario.OrganizerId] = Position.Midfielder, [scenario.PlayerId] = Position.Midfielder },
            positions);
        Assert.Empty(none);
    }
}
