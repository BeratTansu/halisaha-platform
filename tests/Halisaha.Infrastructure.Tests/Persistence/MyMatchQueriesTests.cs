using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Maçlarım gerçek PostgreSQL'de (Dilim 10). Çizgi başlama saati: yaklaşan = kadrodaki açık, başlamamış maçlar;
/// geçmiş = kadrodaki maçların geri kalanı (kendi yoklamamla) + kaçırdığım davetler. Sayfa birleşik listeden kesilir.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MyMatchQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = TestClock.Now;

    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;
    private int _venueId;
    private Guid _ahmet;
    private Guid _mert;
    private Guid _emre;

    public async Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        var districtId = await _graph.CreateDistrictAsync();
        _venueId = await _graph.CreateVenueAsync(districtId);
        (_ahmet, _mert, _emre) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task Upcoming_IsMyRostersOpenMatchesNotStartedYet_EarliestFirst_InOneCommand()
    {
        var joined = await SaveAsync(_ahmet, Now.AddDays(2), (m, r) => Join(m, _mert, r));
        var mine = await SaveAsync(_mert, Now.AddDays(1));
        await SaveAsync(_ahmet, Now.AddDays(3), (m, r) => Join(m, _mert, r), m => m.Cancel(_ahmet, Now.AddHours(-1)));
        await SaveAsync(_ahmet, Now.AddHours(-1), (m, r) => Join(m, _mert, r)); // başladı
        await SaveAsync(_ahmet, Now.AddDays(1), (m, r) => Join(m, _emre, r)); // Mert yok
        await SaveAsync(_ahmet, Now.AddDays(4), (m, r) => r.Add(Invite(m, _mert))); // davet kadro değil
        _commands.Clear();

        var rows = await Upcoming(_mert);

        Assert.Single(_commands.Commands);
        Assert.Equal([(mine, true), (joined, false)], rows.Select(r => (r.MatchId, r.IsOrganizer)));
        Assert.All(rows, r => Assert.Equal((MatchStatus.Open, false, (Attendance?)null), (r.Status, r.IsMissedInvitation, r.MyAttendance)));
        Assert.Equal([1, 2], rows.Select(r => r.RosterCount));
        Assert.All(rows, r => Assert.Matches(@"^\S+ \S\.$", r.OrganizerDisplayName));
    }

    [Fact]
    public async Task Past_IsTheRestOfMyRosters_WithMyOwnAttendance_PlusMissedInvitations_NewestFirst_InOneCommand()
    {
        var absent = await SaveAsync(_ahmet, Now.AddDays(-2), (m, r) => { Join(m, _mert, r); Join(m, _emre, r); },
            m => Complete(m, _ahmet, (_mert, Attendance.Absent), (_emre, Attendance.Present)));
        var organized = await SaveAsync(_mert, Now.AddDays(-5), after: m => Complete(m, _mert));
        var started = await SaveAsync(_ahmet, Now.AddHours(-1), (m, r) => Join(m, _mert, r));
        var cancelled = await SaveAsync(_ahmet, Now.AddDays(1), (m, r) => Join(m, _mert, r), m => m.Cancel(_ahmet, Now.AddHours(-1)));
        var missed = await SaveAsync(_ahmet, Now.AddDays(-3), (m, r) => r.Add(Invite(m, _mert)));

        await SaveAsync(_ahmet, Now.AddDays(-4), (m, r) => r.Add(Invite(m, _mert)), m => m.Cancel(_ahmet, m.StartsAt.AddHours(-1))); // iptal: kaçırılacak bir şey yoktu
        await SaveAsync(_ahmet, Now.AddDays(-6), (m, r) =>
        {
            var invitation = Invite(m, _mert);
            RequestPolicy.Withdraw(m, invitation, _ahmet, m.StartsAt.AddHours(-2));
            r.Add(invitation);
        }); // geri çekilmiş davet
        await SaveAsync(_ahmet, Now.AddDays(-7), (m, r) => r.Add(RequestPolicy.Apply(m, _mert, [], m.StartsAt.AddHours(-3)))); // başvuru, davet değil
        await SaveAsync(_ahmet, Now.AddDays(5), (m, r) => r.Add(Invite(m, _mert))); // daha başlamadı: gelen kutusunda
        await SaveAsync(_ahmet, Now.AddDays(2), (m, r) => Join(m, _mert, r)); // yaklaşan
        await SaveAsync(_ahmet, Now.AddDays(-1), (m, r) => r.Add(Invite(m, _emre))); // Emre'nin kaçırdığı
        _commands.Clear();

        var rows = await Past(_mert);

        Assert.Single(_commands.Commands);
        Assert.Equal(
            [
                (cancelled, MatchStatus.Cancelled, false, false, (Attendance?)Attendance.NotRecorded),
                (started, MatchStatus.Open, false, false, Attendance.NotRecorded),
                (absent, MatchStatus.Completed, false, false, Attendance.Absent), // Emre "geldi"; Mert yalnızca kendininkini görür
                (missed, MatchStatus.Open, false, true, null),
                (organized, MatchStatus.Completed, true, false, Attendance.Present),
            ],
            rows.Select(r => (r.MatchId, r.Status, r.IsOrganizer, r.IsMissedInvitation, r.MyAttendance)));
        Assert.Equal(1, rows.Single(r => r.MatchId == missed).RosterCount); // kaçırılan maçın kadrosu: yalnızca Ahmet
    }

    [Fact]
    public async Task Past_IsPagedAfterPlayedAndMissedAreMerged()
    {
        var expected = new List<Guid>();
        for (var day = 1; day <= 5; day++)
        {
            // Sırayla oynanan, kaçırılan, oynanan...: sayfa iki kolun birleşiminden kesilmezse sıra bozulur.
            expected.Add(day % 2 == 1
                ? await SaveAsync(_ahmet, Now.AddDays(-day), (m, r) => Join(m, _mert, r))
                : await SaveAsync(_ahmet, Now.AddDays(-day), (m, r) => r.Add(Invite(m, _mert))));
        }

        var middle = await Past(_mert, skip: 1, take: 3);

        Assert.Equal(expected[1..4], middle.Select(r => r.MatchId));
    }

    [Fact]
    public async Task Upcoming_IsPagedAndTiesBreakByMatchId()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            ids.Add(await SaveAsync(_ahmet, Now.AddDays(1), (m, r) => Join(m, _mert, r))); // aynı saat
        }

        var all = await Upcoming(_mert);
        var second = await Upcoming(_mert, skip: 2, take: 2);

        Assert.Equal(ids.Order(), all.Select(r => r.MatchId));
        Assert.Equal(all.Skip(2).Select(r => r.MatchId), second.Select(r => r.MatchId));
    }

    private async Task<IReadOnlyList<MyMatchRow>> Upcoming(Guid playerId, int skip = 0, int take = 50)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMyMatchQueries>().ListUpcomingAsync(playerId, Now, skip, take, CancellationToken.None);
    }

    private async Task<IReadOnlyList<MyMatchRow>> Past(Guid playerId, int skip = 0, int take = 50)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMyMatchQueries>().ListPastAsync(playerId, Now, skip, take, CancellationToken.None);
    }

    /// <summary>Maçı domain kurallarıyla, başlamadan bir gün önce açılmış gibi kurar ve kaydeder.</summary>
    private async Task<Guid> SaveAsync(Guid organizerId, DateTimeOffset startsAt, Action<Match, List<MatchRequest>>? before = null, Action<Match>? after = null)
    {
        var match = Match.Create(organizerId, _venueId, MatchType.Mixed, startsAt, 14, 0, null, startsAt.AddDays(-1));
        var requests = new List<MatchRequest>();
        before?.Invoke(match, requests);
        after?.Invoke(match);

        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        context.MatchRequests.AddRange(requests);
        await context.SaveChangesAsync();
        return match.Id;
    }

    private static void Join(Match match, Guid playerId, List<MatchRequest> requests)
    {
        var request = RequestPolicy.Apply(match, playerId, [], match.StartsAt.AddHours(-3));
        RequestPolicy.Accept(match, request, match.OrganizerUserId, match.StartsAt.AddHours(-2));
        requests.Add(request);
    }

    private static MatchRequest Invite(Match match, Guid playerId) =>
        RequestPolicy.Invite(match, match.OrganizerUserId, playerId, [], 0, match.StartsAt.AddHours(-3));

    private static void Complete(Match match, Guid organizerId, params (Guid Player, Attendance Attendance)[] players)
    {
        var completedAt = match.StartsAt.AddHours(1);
        match.Complete(organizerId, completedAt);
        foreach (var (player, attendance) in players)
        {
            match.RecordAttendance(organizerId, player, attendance, completedAt);
        }
    }
}
