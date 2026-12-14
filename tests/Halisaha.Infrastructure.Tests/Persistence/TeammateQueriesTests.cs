using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Players;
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
/// <see cref="ITeammateQueries"/> gerçek PostgreSQL'de (Dilim 10, karar 1A): yalnızca tamamlanmış maçta ikisi de şu an
/// "geldi" olanlar, en son oynanan üstte, tek SQL, "Ad S.".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class TeammateQueriesTests(PostgresFixture fixture) : IAsyncLifetime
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
    public async Task OnlyPlayersWhoWerePresentWithMe_InACompletedMatch_AreListed_NewestFirst_InOneCommand()
    {
        var (ahmet, mert, emre, can, selin) = (await Player(), await Player(), await Player(), await Player(), await Player());
        // Maç 1 (eski): Ahmet açar, Mert ve Emre gelir, Can gelmez.
        await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Present), (emre, Attendance.Present), (can, Attendance.Absent));
        // Maç 2 (yeni): Mert açar, Ahmet gelir.
        await CompletedAsync(mert, TestClock.StartsAt.AddDays(3), (ahmet, Attendance.Present));
        // Açık maç: Selin kadroda ama maç oynanmadı.
        await OpenWithAsync(ahmet, selin, TestClock.StartsAt.AddDays(5));
        _commands.Clear();

        var list = await ListAsync(ahmet);

        Assert.Single(_commands.Commands);
        Assert.Equal(
            [(mert, 2, TestClock.StartsAt.AddDays(3)), (emre, 1, TestClock.StartsAt)],
            list.Select(t => (t.PlayerId, t.MatchesTogether, t.LastPlayedAt))); // Can gelmedi, Selin'le maç oynanmadı, Ahmet kendisi yok
        Assert.All(list, t => Assert.Matches(@"^\S+ \S\.$", t.DisplayName));
    }

    [Fact]
    public async Task ABlock_InEitherDirection_HidesThePlayer()
    {
        // Dilim 26 (B4): engel iki yönde de birlikte oynadıklarım listesinden (ve davet önerisinden) çıkarır.
        var (ahmet, mert, emre) = (await Player(), await Player(), await Player());
        await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Present), (emre, Attendance.Present));
        await using (var context = fixture.CreateContext())
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({mert}, {ahmet}, {TestClock.Now})");
        }

        Assert.Equal([emre], (await ListAsync(ahmet)).Select(t => t.PlayerId));
        Assert.Equal([emre], (await ListAsync(mert)).Select(t => t.PlayerId));
    }

    [Fact]
    public async Task IfIWasNotPresent_IPlayedWithNobody_AndACorrectionFixesTheList()
    {
        var (ahmet, mert, emre) = (await Player(), await Player(), await Player());
        var match = await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Absent), (emre, Attendance.Present));

        var before = await ListAsync(mert);
        await CorrectAsync(match, ahmet, mert, Attendance.Present); // Mert aslında gelmiş
        var after = await ListAsync(mert);

        Assert.Empty(before);
        Assert.Equal(new[] { ahmet, emre }.Order(), after.Select(t => t.PlayerId).Order()); // organizatör de sayılır: sahadaydı
    }

    [Fact]
    public async Task TheListIsCutAtTake_KeepingTheMostRecent_NotTheMostFrequent()
    {
        var (ahmet, mert, emre, can) = (await Player(), await Player(), await Player(), await Player());
        // Mert en sık (2 maç) ama en eski: "en çok oynanan önce" sıralaması onu öne alırdı.
        await CompletedAsync(ahmet, TestClock.StartsAt.AddDays(-1), (mert, Attendance.Present));
        await CompletedAsync(ahmet, TestClock.StartsAt, (mert, Attendance.Present));
        await CompletedAsync(ahmet, TestClock.StartsAt.AddDays(1), (emre, Attendance.Present));
        await CompletedAsync(ahmet, TestClock.StartsAt.AddDays(2), (can, Attendance.Present));

        var list = await ListAsync(ahmet, take: 2);

        Assert.Equal([can, emre], list.Select(t => t.PlayerId));
    }

    [Fact]
    public async Task SomeoneWithoutMatches_GetsAnEmptyList()
    {
        Assert.Empty(await ListAsync(Guid.NewGuid()));
    }

    // ---- yardımcılar: hepsi domain'in public akışıyla ----

    private Task<Guid> Player() => _graph.CreatePlayerAsync(_districtId);

    private async Task<IReadOnlyList<TeammateResult>> ListAsync(Guid playerId, int take = 50)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ITeammateQueries>().ListAsync(playerId, take, CancellationToken.None);
    }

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
        match.Complete(organizerId, completedAt);
        foreach (var (player, attendance) in players)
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

    private async Task CorrectAsync(Guid matchId, Guid organizerId, Guid playerId, Attendance attendance)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        match.RecordAttendance(organizerId, playerId, attendance, match.CompletedAt!.Value.AddHours(2));
        await context.SaveChangesAsync();
    }
}
