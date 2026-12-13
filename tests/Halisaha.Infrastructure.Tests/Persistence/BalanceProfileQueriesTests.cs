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
/// Dilim 25: takım dengelemenin okuduğu veri. Özellik puanları oyun puanının kuralıyla sayılır (ikisi de şu an "geldi"); yakın
/// geçmiş oynanan kadrolardan, en yeni <see cref="IBalanceProfileQueries.RecentWindow"/> maç.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BalanceProfileQueriesTests(PostgresFixture fixture) : IAsyncLifetime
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
    public async Task AttributeRatings_CountOnlyWhileBothArePresent()
    {
        var (ahmet, mert, emre, match) = await CompletedMatchWithThreeAsync(daysAhead: 0);
        PlayerAttribute attribute;
        await using (var context = fixture.CreateContext())
        {
            var loaded = await GraphBuilder.LoadMatchWithRosterAsync(context, match);
            attribute = RatingAttributes.Expected(loaded, emre)[0]; // oynadığı hatta göre sorulanlardan biri
            context.Ratings.Add(RatingPolicy.Rate(loaded, mert, emre, 4, Attributes(loaded, emre, 5), [], loaded.StartsAt.AddHours(1)));
            context.Ratings.Add(RatingPolicy.Rate(loaded, ahmet, emre, 4, Attributes(loaded, emre, 2), [], loaded.StartsAt.AddHours(1)));
            await context.SaveChangesAsync();
        }

        var before = (await GetAsync(emre))[emre];
        Assert.Equal((2, 3.5), before.Ratings.Where(r => r.Attribute == attribute).Select(r => (r.Count, r.Average)).Single());

        // Mert "gelmedi" yapılırsa onun puanı sayılmaz (yoklama düzeltilince kendiliğinden).
        await using (var context = fixture.CreateContext())
        {
            var loaded = await GraphBuilder.LoadMatchWithRosterAsync(context, match);
            loaded.RecordAttendance(ahmet, mert, Attendance.Absent, loaded.StartsAt.AddHours(2));
            await context.SaveChangesAsync();
        }

        var after = (await GetAsync(emre))[emre];
        Assert.Equal((1, 2.0), after.Ratings.Where(r => r.Attribute == attribute).Select(r => (r.Count, r.Average)).Single());
    }

    [Fact]
    public async Task TheProfile_GivesPositions_AndProvisionalAttributes_UntilAssessed()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var mert = await _graph.CreatePlayerAsync(districtId);

        var snapshot = (await GetAsync(mert))[mert];

        await using var context = fixture.CreateContext();
        var profile = await context.PlayerProfiles.SingleAsync(p => p.UserId == mert);
        Assert.Equal((profile.PreferredPosition, profile.SecondaryPosition, profile.Side), (snapshot.Primary, snapshot.Secondary, snapshot.Side));
        Assert.All(snapshot.Assessed, a => Assert.Equal(profile.SkillLevel, a.Value));
        Assert.Empty(snapshot.Ratings);
        Assert.Empty(snapshot.Recent);
    }

    [Fact]
    public async Task Recent_IsTheNewestPlayedMatches_WithTheirSpotAndFormation()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var matches = new List<Guid>();
        for (var day = 0; day < IBalanceProfileQueries.RecentWindow + 1; day++)
        {
            matches.Add(await CompletedMatchAsync(venueId, ahmet, [mert], day));
        }

        var recent = (await GetAsync(mert))[mert].Recent;

        Assert.Equal(matches.AsEnumerable().Reverse().Take(IBalanceProfileQueries.RecentWindow), recent.Select(r => r.MatchId));
        await using var context = fixture.CreateContext();
        var newest = await GraphBuilder.LoadMatchWithRosterAsync(context, matches[^1]);
        var participation = newest.Participations.Single(p => p.PlayerId == mert);
        var spot = recent[0];
        Assert.Equal((participation.PlayedTeam, participation.PlayedLine, participation.PlayedOrder), ((Team?)spot.Team, (Position?)spot.Line, (int?)spot.Order));
        Assert.Equal(spot.Team == Team.A ? newest.PlayedFormationA : newest.PlayedFormationB, spot.Formation);
    }

    [Fact]
    public async Task Recent_CarriesTheFormationOfThePlayersOwnTeam()
    {
        // Karma maç, iki takımın dizilişi farklı: Mert B'de oynadı, onun yeri B'nin dizilişiyle okunur.
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var match = Match.Create(ahmet, venueId, MatchType.Mixed, TestClock.StartsAt, 10, 0, null, TestClock.Now);
        var request = RequestPolicy.Apply(match, mert, [], TestClock.Now);
        RequestPolicy.Accept(match, request, ahmet, TestClock.Now);
        match.ArrangeLineup(ahmet, new LineupPlan(new Formation(2, 1, 1), new Formation(1, 2, 1),
            [new LineupPlacement(ahmet, Team.A, Position.Goalkeeper, 0), new LineupPlacement(mert, Team.B, Position.Midfielder, 1)]), TestClock.Now);
        match.Complete(ahmet, TestClock.CompletedAt);
        match.RecordAttendance(ahmet, mert, Attendance.Present, TestClock.CompletedAt);
        await using (var context = fixture.CreateContext())
        {
            context.Matches.Add(match);
            context.MatchRequests.Add(request);
            await context.SaveChangesAsync();
        }

        var spot = Assert.Single((await GetAsync(mert))[mert].Recent);

        Assert.Equal((Team.B, Position.Midfielder, 1, new Formation(1, 2, 1)), (spot.Team, spot.Line, spot.Order, spot.Formation));
    }

    [Fact]
    public async Task UnknownIds_AreLeftOut()
    {
        Assert.Empty(await GetAsync(Guid.NewGuid()));
        using var scope = _services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<IBalanceProfileQueries>().GetAsync([], CancellationToken.None));
    }

    private async Task<IReadOnlyDictionary<Guid, BalanceProfileSnapshot>> GetAsync(params Guid[] ids)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IBalanceProfileQueries>().GetAsync(ids, CancellationToken.None);
    }

    private async Task<(Guid Ahmet, Guid Mert, Guid Emre, Guid Match)> CompletedMatchWithThreeAsync(int daysAhead)
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var emre = await _graph.CreatePlayerAsync(districtId);
        var match = await CompletedMatchAsync(venueId, ahmet, [mert, emre], daysAhead);
        return (ahmet, mert, emre, match);
    }

    /// <summary>
    /// Rakipli maç (herkes A'da: herkes herkesi puanlayabilir), herkes geldi; tamamlanınca planın fotoğrafı oynanan kadro olur
    /// (Dilim 22).
    /// </summary>
    private async Task<Guid> CompletedMatchAsync(int venueId, Guid organizer, Guid[] players, int daysAhead)
    {
        var startsAt = TestClock.StartsAt.AddDays(daysAhead);
        var match = Match.Create(organizer, venueId, MatchType.WithOpponent, startsAt, 5, 0, null, TestClock.Now);
        var requests = players.Select(p =>
        {
            var request = RequestPolicy.Apply(match, p, [], TestClock.Now);
            RequestPolicy.Accept(match, request, organizer, TestClock.Now);
            return request;
        }).ToList();
        match.Complete(organizer, startsAt.AddHours(1));
        foreach (var player in players)
        {
            match.RecordAttendance(organizer, player, Attendance.Present, startsAt.AddHours(1));
        }

        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        context.MatchRequests.AddRange(requests);
        await context.SaveChangesAsync();
        return match.Id;
    }

    private static AttributeRatingInput[] Attributes(Match match, Guid rateeId, int value) =>
        [.. RatingAttributes.Expected(match, rateeId).Select(a => new AttributeRatingInput(a, value, true))];
}
