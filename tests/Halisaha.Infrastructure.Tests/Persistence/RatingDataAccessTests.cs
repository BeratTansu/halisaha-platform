using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Puanın veri erişimi gerçek PostgreSQL'de (Dilim 9): kilitsiz maç okuması, puanlayanın geçmişi ve puan sayfası sorgusu
/// (tek SQL; başkasının verdiği puan dönmez).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RatingDataAccessTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task GetWithRoster_NeedsNoTransaction_TakesNoLock_AndLoadsTheRoster()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        _commands.Clear();

        using var scope = _services.CreateScope();
        var match = await scope.ServiceProvider.GetRequiredService<IMatchRepository>().GetWithRosterAsync(scenario.MatchId, CancellationToken.None);

        Assert.Equal(2, match!.Participations.Count);
        Assert.DoesNotContain(_commands.Commands, c => c.Contains("FOR NO KEY UPDATE") || c.Contains("FOR UPDATE"));
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IMatchRepository>().GetWithRosterAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task RaterHistory_IsOnlyThisRatersRatingsInThisMatch()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        var other = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        await RateAsync(scenario.MatchId, scenario.PlayerId, scenario.OrganizerId, 4); // oyuncu → organizatör
        await RateAsync(scenario.MatchId, scenario.OrganizerId, scenario.PlayerId, 2); // başka puanlayan
        await RateAsync(other.MatchId, other.PlayerId, other.OrganizerId, 5); // başka maç

        using var scope = _services.CreateScope();
        var history = await scope.ServiceProvider.GetRequiredService<IRatingRepository>()
            .GetRaterHistoryAsync(scenario.MatchId, scenario.PlayerId, CancellationToken.None);

        var only = Assert.Single(history);
        Assert.Equal((scenario.OrganizerId, 4), (only.RateeId, only.Score));
    }

    [Fact]
    public async Task RatingSheet_IsOneCommand_AndCarriesOnlyTheScoresThisRaterGave()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        await RateAsync(scenario.MatchId, scenario.PlayerId, scenario.OrganizerId, 4);
        await RateAsync(scenario.MatchId, scenario.OrganizerId, scenario.PlayerId, 2); // organizatörün verdiği: oyuncuya görünmemeli (G4)
        _commands.Clear();

        using var scope = _services.CreateScope();
        var sheet = await scope.ServiceProvider.GetRequiredService<IMatchQueries>()
            .GetRatingSheetAsync(scenario.MatchId, scenario.PlayerId, CancellationToken.None);

        Assert.Single(_commands.Commands);
        Assert.Equal(
            [(scenario.OrganizerId, (int?)4), (scenario.PlayerId, null)],
            sheet!.Players.Select(p => (p.PlayerId, p.MyScore))); // kendine verilen 2, kendi satırında görünmez
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetRatingSheetAsync(Guid.NewGuid(), scenario.PlayerId, CancellationToken.None));
    }

    private async Task RateAsync(Guid matchId, Guid raterId, Guid rateeId, int score)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        context.Ratings.Add(RatingPolicy.Rate(match, raterId, rateeId, score, [], TestClock.CompletedAt));
        await context.SaveChangesAsync();
    }
}
