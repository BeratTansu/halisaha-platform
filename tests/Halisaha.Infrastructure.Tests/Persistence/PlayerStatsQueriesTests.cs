using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// <see cref="IPlayerStatsQueries"/> gerçek PostgreSQL'de (Dilim 9): hangi puan ve hangi yoklama sayılır, son N maç,
/// tek SQL. Eşik ve yuvarlama domain'de (PlayerStatsTests); burada yalnızca ham sayımlar.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PlayerStatsQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;
    private int _districtId;
    private int _venueId;

    public async Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        _districtId = await _graph.CreateDistrictAsync();
        _venueId = await _graph.CreateVenueAsync(_districtId);
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task Rating_CountsOnlyScoresBetweenPlayersWhoAreNowPresent_AndACorrectionFixesItWithoutDeletingAnything()
    {
        var (ahmet, mert, emre, can) = (await Player(), await Player(), await Player(), await Player());
        var match = await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Present), (emre, Attendance.Present), (can, Attendance.Present));
        await RateAsync(match, (ahmet, mert, 4), (emre, mert, 5), (can, mert, 3));

        var before = (await GetAsync(mert))[mert];
        await CorrectAsync(match, ahmet, can, Attendance.Absent); // Can aslında gelmemiş: verdiği 3 artık sayılmaz
        var after = (await GetAsync(mert))[mert];

        Assert.Equal((3, (double?)4.0), (before.RatingCount, before.RatingAverage));
        Assert.Equal((2, (double?)4.5), (after.RatingCount, after.RatingAverage));
        Assert.Equal(3, await CountRatingsAsync(match)); // puan silinmedi, yalnızca sayılmıyor
    }

    [Fact]
    public async Task SkillLevel_ComesFromTheProfile_InTheSameRow()
    {
        // Dilim 18: takım dengeleme seviyeyi puanlarla aynı satırdan okur.
        var mert = await Player();
        await using (var context = fixture.CreateContext())
        {
            // Test verisi: seviye doğrudan kolona (üretimde yalnızca profil soruları yazar, Dilim 22).
            await context.PlayerProfiles.Where(p => p.UserId == mert).ExecuteUpdateAsync(s => s.SetProperty(p => p.SkillLevel, 5));
        }

        Assert.Equal(5, (await GetAsync(mert))[mert].SkillLevel);
    }

    [Fact]
    public async Task Rating_GivenToSomeoneLaterMarkedAbsent_IsNotCounted()
    {
        var (ahmet, mert, emre) = (await Player(), await Player(), await Player());
        var match = await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Present), (emre, Attendance.Present));
        await RateAsync(match, (emre, mert, 1));

        await CorrectAsync(match, ahmet, mert, Attendance.Absent);

        var mertStats = (await GetAsync(mert))[mert];
        Assert.Equal((0, (double?)null), (mertStats.RatingCount, mertStats.RatingAverage));
    }

    [Fact]
    public async Task Reliability_IsTheLastTenMarkedMatches_NewestFirst_LeavingOutOwnMatchesUnmarkedAndUnfinishedOnes()
    {
        var (organizer, mert) = (await Player(), await Player());

        // 11 sayılan maç: en eskisi (i = 0) "gelmedi", diğerleri "geldi". Pencere 10: en eski düşmeli.
        for (var i = 0; i < 11; i++)
        {
            await CompletedAsync(organizer, TestClock.StartsAt.AddDays(i), (mert, i == 0 ? Attendance.Absent : Attendance.Present));
        }

        // Sayılmayanlar, hepsi daha yeni (pencereye girmeye çalışırlar): Mert'in kendi maçı, işaretlenmemiş maç, açık maç.
        await CompletedAsync(mert, TestClock.StartsAt.AddDays(20), (organizer, Attendance.Present));
        await CompletedAsync(organizer, TestClock.StartsAt.AddDays(21), (mert, Attendance.NotRecorded));
        await OpenWithAsync(organizer, mert, TestClock.StartsAt.AddDays(22));

        var stats = (await GetAsync(mert))[mert];

        Assert.Equal(MatchRules.ReliabilityWindow, stats.RecentAttendance.Count);
        Assert.All(stats.RecentAttendance, a => Assert.Equal(Attendance.Present, a)); // en eski "gelmedi" pencerenin dışında
    }

    [Fact]
    public async Task Reliability_LeavesOutTheMatchesHeOrganized_ERule()
    {
        // Organizatör tamamlayınca kendiliğinden "geldi" olur: sayılsaydı herkes kendi maçlarıyla güvenilirliğini şişirirdi.
        var (ahmet, mert) = (await Player(), await Player());
        await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Present));
        await CompletedAsync(ahmet, TestClock.StartsAt.AddDays(1), (mert, Attendance.Present));
        await CompletedAsync(mert, TestClock.StartsAt.AddDays(2), (ahmet, Attendance.Present));

        var stats = await GetAsync(mert, ahmet);

        Assert.Equal(2, stats[mert].RecentAttendance.Count); // 3 değil: eşiğin altında kalır, özet gösterilmez
        Assert.Single(stats[ahmet].RecentAttendance); // Ahmet'in de yalnızca Mert'in maçı
    }

    [Fact]
    public async Task ManyPlayers_AreOneSqlCommand_AnUnknownIdIsLeftOut_AndAnEmptyListAsksNothing()
    {
        var (ahmet, mert) = (await Player(), await Player());
        _commands.Clear();

        var stats = await GetAsync(ahmet, mert, Guid.NewGuid());
        var commandsForThree = _commands.Commands.Count;
        var empty = await GetAsync();

        Assert.Equal(1, commandsForThree);
        Assert.Single(_commands.Commands); // boş liste veritabanına gitmedi
        Assert.Equal(new[] { ahmet, mert }.Order(), stats.Keys.Order()); // iki taraf da sıralı: Guid sırası yazı-tura
        Assert.Empty(empty);
        Assert.Equal((0, (double?)null, 0), (stats[mert].RatingCount, stats[mert].RatingAverage, stats[mert].RecentAttendance.Count));
    }

    // ---- yardımcılar: hepsi domain'in public akışıyla ----

    private Task<Guid> Player() => _graph.CreatePlayerAsync(_districtId);

    private async Task<IReadOnlyDictionary<Guid, PlayerStatsSnapshot>> GetAsync(params Guid[] playerIds)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IPlayerStatsQueries>().GetAsync(playerIds, CancellationToken.None);
    }

    /// <summary>Maç açılır, oyuncular kabul edilir, başlangıçtan 1 saat sonra tamamlanır, yoklama girilir.</summary>
    private async Task<Guid> CompletedAsync(Guid organizerId, DateTimeOffset startsAt, params (Guid Player, Attendance Attendance)[] players)
    {
        var match = Match.Create(organizerId, _venueId, MatchType.Mixed, startsAt, 14, 0, null, startsAt.AddDays(-1));
        var requests = new List<MatchRequest>();
        foreach (var (player, _) in players)
        {
            var request = RequestPolicy.Apply(match, player, [], startsAt.AddHours(-3));
            RequestPolicy.Accept(match, request, organizerId, startsAt.AddHours(-2));
            requests.Add(request);
        }

        var completedAt = startsAt.AddHours(1);
        match.CompleteAsOneTeam(organizerId, completedAt);
        foreach (var (player, attendance) in players.Where(p => p.Attendance != Attendance.NotRecorded))
        {
            match.RecordAttendance(organizerId, player, attendance, completedAt);
        }

        await SaveAsync(match, requests);
        return match.Id;
    }

    private async Task OpenWithAsync(Guid organizerId, Guid playerId, DateTimeOffset startsAt)
    {
        var match = Match.Create(organizerId, _venueId, MatchType.Mixed, startsAt, 14, 0, null, startsAt.AddDays(-1));
        var request = RequestPolicy.Apply(match, playerId, [], startsAt.AddHours(-3));
        RequestPolicy.Accept(match, request, organizerId, startsAt.AddHours(-2));
        await SaveAsync(match, [request]);
    }

    private async Task SaveAsync(Match match, IEnumerable<MatchRequest> requests)
    {
        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        context.MatchRequests.AddRange(requests);
        await context.SaveChangesAsync();
    }

    private async Task RateAsync(Guid matchId, params (Guid Rater, Guid Ratee, int Score)[] ratings)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        foreach (var (rater, ratee, score) in ratings)
        {
            context.Ratings.Add(TestRatings.Rate(match, rater, ratee, score, [], match.CompletedAt!.Value.AddHours(1)));
        }

        await context.SaveChangesAsync();
    }

    private async Task CorrectAsync(Guid matchId, Guid organizerId, Guid playerId, Attendance attendance)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        match.RecordAttendance(organizerId, playerId, attendance, match.CompletedAt!.Value.AddHours(2));
        await context.SaveChangesAsync();
    }

    private async Task<int> CountRatingsAsync(Guid matchId)
    {
        await using var context = fixture.CreateContext();
        return context.Ratings.Count(r => r.MatchId == matchId);
    }
}
