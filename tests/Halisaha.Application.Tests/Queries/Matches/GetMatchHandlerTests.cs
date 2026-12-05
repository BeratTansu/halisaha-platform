using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Venues;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>
/// Detayın hesaplanan kısmı: eksik oyuncu ve görünen durum, saklanan gerçeklerden ve TimeProvider'ın "şu an"ından.
/// Durum tablosunun tamamı domain testlerinde (MatchStateTests); burada handler'ın doğru girdileri verdiği sınanır.
/// </summary>
public class GetMatchHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);
    private static readonly Guid MatchId = Guid.Parse("0d6f2c1a-7b3e-4c5d-9e8f-1a2b3c4d5e6f");

    private readonly FakeMatchQueries _matches = new();

    [Fact]
    public async Task UnknownMatch_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() => HandleAsync(at: StartsAt.AddDays(-1)));

        Assert.Equal("match.not_found", exception.Code);
        Assert.Equal(DomainErrorKind.NotFound, exception.Kind);
    }

    [Fact]
    public async Task OpenMatch_WithFreeSpots_IsOpen_AndCountsMissingPlayers()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3);

        var result = await HandleAsync(at: StartsAt.AddHours(-1));

        Assert.Equal(MatchId, _matches.ReceivedMatchId);
        Assert.Equal(9, result.MissingPlayers); // 14 - (2 dışarıdan + 3 kadroda)
        Assert.Equal(MatchState.Open, result.State);
        Assert.Equal("Ahmet Y.", result.OrganizerDisplayName);
        Assert.Equal(StartsAt, result.StartsAt);
    }

    [Fact]
    public async Task NoFreeSpot_BeforeKickOff_IsFull()
    {
        _matches.Single = Snapshot(capacity: 10, external: 4, roster: 6);

        var result = await HandleAsync(at: StartsAt.AddHours(-1));

        Assert.Equal((0, MatchState.Full), (result.MissingPlayers, result.State));
    }

    [Fact]
    public async Task TheSameMatch_ReadAfterKickOff_IsStarted() // durum saklanmıyor: saat ilerleyince kendiliğinden değişir
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3);

        Assert.Equal(MatchState.Started, (await HandleAsync(at: StartsAt)).State);
    }

    [Fact]
    public async Task CancelledMatch_IsStillReturned_AsCancelled()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3) with { Status = MatchStatus.Cancelled };

        Assert.Equal(MatchState.Cancelled, (await HandleAsync(at: StartsAt.AddHours(-1))).State);
    }

    [Fact]
    public async Task Roster_OfAnUnknownMatch_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new GetRosterHandler(_matches, new FixedTimeProvider(StartsAt)).HandleAsync(new GetRosterQuery(MatchId, Mert), CancellationToken.None));

        Assert.Equal(("match.not_found", DomainErrorKind.NotFound), (exception.Code, exception.Kind));
    }

    // ---- isteyenin düğmeleri (Dilim 13) ----

    [Fact]
    public async Task TheViewer_IsAskedForTheSignedInUser()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3);

        await HandleAsync(at: StartsAt.AddHours(-1));

        Assert.Equal(Mert, _matches.ReceivedViewerId);
    }

    [Fact]
    public async Task APendingApplication_BeforeKickOff_CanBeWithdrawn_WithItsId()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3) with { Viewer = MertApplied };

        var viewer = (await HandleAsync(at: StartsAt.AddHours(-1))).Viewer;

        Assert.Equal((ViewerRelation.Applicant, RequestId), (viewer.Relation, viewer.RequestId));
        Assert.Equal([ViewerAction.Withdraw], viewer.Actions);
    }

    [Fact]
    public async Task TheButtons_FollowTheSameNowAsTheState() // saat 20:00'yi geçince düğme kendiliğinden kalkar
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3) with { Viewer = MertApplied };

        var detail = await HandleAsync(at: StartsAt);

        Assert.Equal((MatchState.Started, 0), (detail.State, detail.Viewer.Actions.Count));
    }

    [Fact]
    public async Task AStranger_CanApply_EvenToAFullMatch() // Dilim 8, karar A: başvuru yer açılmasını bekler
    {
        _matches.Single = Snapshot(capacity: 10, external: 4, roster: 6);

        Assert.Equal([ViewerAction.Apply], (await HandleAsync(at: StartsAt.AddHours(-1))).Viewer.Actions);
    }

    [Fact]
    public async Task WithoutAProfile_ThereIsNoButton()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3) with { ViewerHasProfile = false };

        Assert.Empty((await HandleAsync(at: StartsAt.AddHours(-1))).Viewer.Actions);
    }

    [Fact]
    public async Task AnEmptyActor_IsAProgrammingError() =>
        await Assert.ThrowsAsync<ArgumentException>(() => new GetMatchHandler(_matches, new FixedTimeProvider(StartsAt))
            .HandleAsync(new GetMatchQuery(MatchId, Guid.Empty), CancellationToken.None));

    [Fact]
    public async Task Roster_IsAskedForTheSignedInUser_AtTheServersNow()
    {
        _matches.Roster = new MatchRosterResult([], 0, MatchType.Mixed, 10);
        var now = StartsAt.AddMinutes(-30);

        await new GetRosterHandler(_matches, new FixedTimeProvider(now)).HandleAsync(new GetRosterQuery(MatchId, Mert), CancellationToken.None);

        // "Şu an" telefon penceresi (G2) için: sunucunun saati sorguya gider.
        Assert.Equal((MatchId, Mert, (DateTimeOffset?)now), (_matches.ReceivedMatchId, _matches.ReceivedViewerId, _matches.ReceivedNow));
    }

    [Fact]
    public async Task Roster_ComesWithItsLineup_FromThePlayersInListOrder()
    {
        // Dilim 15: sorgu kadroyu getirir, saha handler'da domain kuralıyla eklenir; yer listedeki sırayı taşır.
        _matches.Roster = new MatchRosterResult(
            [new RosterPlayerResult("Ahmet Y.", Position.Midfielder, true, false, null), new RosterPlayerResult("Can Ö.", Position.Goalkeeper, false, true, null)],
            1,
            MatchType.WithOpponent,
            5);

        var roster = await new GetRosterHandler(_matches, new FixedTimeProvider(StartsAt)).HandleAsync(new GetRosterQuery(MatchId, Mert), CancellationToken.None);

        var team = Assert.Single(roster.Lineup!.Teams);
        Assert.True(roster.Lineup.HasOpponent);
        Assert.Equal([1, 0], team.Slots.Where(s => s.PlayerIndex is not null).Select(s => s.PlayerIndex!.Value));
        Assert.Single(team.Slots, s => s.IsExternal);
    }

    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid RequestId = Guid.Parse("6b2c3d4e-5f60-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly MatchViewerRow Stranger = new(false, false, null, null, false);
    private static readonly MatchViewerRow MertApplied = new(false, false, RequestId, RequestType.Application, false);

    private Task<MatchDetailResult> HandleAsync(DateTimeOffset at) =>
        new GetMatchHandler(_matches, new FixedTimeProvider(at)).HandleAsync(new GetMatchQuery(MatchId, Mert), CancellationToken.None);

    private static MatchSnapshot Snapshot(int capacity, int external, int roster) => new(
        MatchId, MatchType.Mixed, MatchStatus.Open, StartsAt, capacity, external, roster, "Kramponsuz gelmeyin.", "Ahmet Y.",
        new VenueResult(7, "Arena", "Moda Cd. 1", 40.98, 29.03, true, new LocationSummary(1, "Kadıköy"), new LocationSummary(34, "İstanbul")),
        Stranger, ViewerHasProfile: true);
}
