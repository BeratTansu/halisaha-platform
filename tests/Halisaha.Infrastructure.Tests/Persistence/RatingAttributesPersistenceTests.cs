using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 22: puanın özellikleri satır olarak yazılır ve okunur; puan sayfasının ham hâli oynanan yeri ve bu maçta alınan puan
/// sayısını taşır (sayı yalnızca sıralama için).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RatingAttributesPersistenceTests(PostgresFixture fixture) : IAsyncLifetime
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
    public async Task Attributes_RoundTripWithTheRating_AndComeBackInTheRatersHistory()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync(); // organizatör kalede, oyuncu A'da
        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, scenario.MatchId);
            context.Ratings.Add(RatingPolicy.Rate(match, scenario.PlayerId, scenario.OrganizerId, 4,
                [new AttributeRatingInput(PlayerAttribute.Goalkeeping, 5, true)], [], TestClock.CompletedAt));
            context.Ratings.Add(RatingPolicy.Rate(match, scenario.OrganizerId, scenario.PlayerId, 3,
                [.. PlayerAssessment.FieldAttributes.Select(a => new AttributeRatingInput(a, 3, false))], [], TestClock.CompletedAt));
            await context.SaveChangesAsync();
        }

        await using (var context = fixture.CreateContext())
        {
            var toKeeper = await context.Ratings.SingleAsync(r => r.MatchId == scenario.MatchId && r.RateeId == scenario.OrganizerId);
            var keeper = Assert.Single(toKeeper.Attributes);
            Assert.Equal((PlayerAttribute.Goalkeeping, 5, true), (keeper.Attribute, keeper.Value, keeper.Changed));
        }

        using var scope = _services.CreateScope();
        var history = await scope.ServiceProvider.GetRequiredService<IRatingRepository>()
            .GetRaterHistoryAsync(scenario.MatchId, scenario.OrganizerId, CancellationToken.None);
        Assert.Equal(PlayerAssessment.FieldAttributes, Assert.Single(history).Attributes.Select(a => a.Attribute).Order());
    }

    [Fact]
    public async Task TheRatingSheetSnapshot_CarriesThePlayedPlace_AndHowManyRatingsEachGotInThisMatch()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var emre = await _graph.CreatePlayerAsync(districtId);
        var match = Match.Create(ahmet, venueId, MatchType.WithOpponent, TestClock.StartsAt, 5, 0, null, TestClock.Now);
        var requests = new[] { mert, emre }.Select(p =>
        {
            var request = RequestPolicy.Apply(match, p, [], TestClock.Now);
            RequestPolicy.Accept(match, request, ahmet, TestClock.Now);
            return request;
        }).ToList();
        match.Complete(ahmet, TestClock.CompletedAt);
        match.RecordAttendance(ahmet, mert, Attendance.Present, TestClock.CompletedAt);
        match.RecordAttendance(ahmet, emre, Attendance.Present, TestClock.CompletedAt);
        await using (var context = fixture.CreateContext())
        {
            context.Matches.Add(match);
            context.MatchRequests.AddRange(requests);
            context.Ratings.Add(TestRatings.Rate(match, mert, emre, 4, [], TestClock.CompletedAt));
            context.Ratings.Add(TestRatings.Rate(match, ahmet, emre, 4, [], TestClock.CompletedAt));
            context.Ratings.Add(TestRatings.Rate(match, emre, mert, 4, [], TestClock.CompletedAt));
            await context.SaveChangesAsync();
        }

        using var scope = _services.CreateScope();
        var sheet = await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetRatingSheetAsync(match.Id, ahmet, CancellationToken.None);

        Assert.True(sheet!.HasPlayedLineup);
        Assert.Equal(match.PlayedFormationA, sheet.PlayedFormationA);
        Assert.Equal(
            new Dictionary<Guid, int> { [ahmet] = 0, [mert] = 1, [emre] = 2 },
            sheet.Players.ToDictionary(p => p.PlayerId, p => p.ReceivedCount));
        var emreRow = sheet.Players.Single(p => p.PlayerId == emre);
        var emreParticipation = match.ParticipationOf(emre)!;
        Assert.Equal((emreParticipation.PlayedTeam, emreParticipation.PlayedLine, emreParticipation.PlayedOrder),
            (emreRow.PlayedTeam, emreRow.PlayedLine, emreRow.PlayedOrder));
    }
}
