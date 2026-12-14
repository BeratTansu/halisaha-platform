using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Commands.Friends;

/// <summary>
/// Dilim 26 Parti 2, kadro kartı: Ahmet ile Mert aynı maçın kadrosunda. Ahmet Mert'in satırına dokunur; istemci yalnızca katılımı
/// bilir, kimin olduğunu sunucu bulur. Kadroda olmayan Emre aynı katılımla hiçbir şey yapamaz (404).
/// </summary>
public class RosterCardHandlerTests
{
    private static readonly Guid Ahmet = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Mert = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Emre = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid MatchId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid MertsSpot = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid AhmetsSpot = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeMatchQueries _matches;
    private readonly FakeFriendStore _friends;
    private readonly FakeReportStore _reports = new();

    public RosterCardHandlerTests()
    {
        _matches = new FakeMatchQueries { Log = _log };
        _friends = new FakeFriendStore(_log);
        _friends.Players.UnionWith([Ahmet, Mert, Emre]);
        _matches.Members.UnionWith([(MatchId, Ahmet), (MatchId, Mert)]);
        _matches.RosterMates[(MatchId, MertsSpot)] = new RosterMate(Mert, "Mert K.");
        _matches.RosterMates[(MatchId, AhmetsSpot)] = new RosterMate(Ahmet, "Ahmet Y.");
    }

    private ReportParticipantHandler Report => new(
        _matches,
        new ReportPlayerHandler(_friends, new FakeMatchRepository(_log, new FakeUnitOfWork(_log)), _reports, new FakeUnitOfWork(_log), new FixedTimeProvider(Now)));

    private SendFriendRequestToParticipantHandler Send => new(
        _matches, new SendFriendRequestHandler(new FakeUserQueries(), _friends, new FakeUnitOfWork(_log), new FixedTimeProvider(Now)));

    private Task<SendFriendRequestResult> SendTo(Guid actor, Guid spot, Guid? match = null) =>
        Send.HandleAsync(new SendFriendRequestToParticipantCommand(actor, match ?? MatchId, spot), CancellationToken.None);

    [Fact]
    public async Task FriendRequest_FromTheSpot_SendsTheUsualRequest()
    {
        var result = await SendTo(Ahmet, MertsSpot);

        var request = Assert.Single(_friends.Requests);
        Assert.Equal((Ahmet, Mert), (request.SenderId, request.RecipientId));
        Assert.Equal(("Mert K.", false), (result.DisplayName, result.BecameFriends));
        Assert.Equal(["queries.roster_mate", "uow.begin", "friends.lock", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task FriendRequest_WhenMertHadAlreadyAsked_TheyBecomeFriends()
    {
        await SendTo(Mert, AhmetsSpot);

        var result = await SendTo(Ahmet, MertsSpot);

        Assert.True(result.BecameFriends);
        Assert.Single(_friends.Friendships);
    }

    [Fact]
    public async Task FriendRequest_FromOutside_Is404_OwnSpot_Is400_Blocked_IsTheUsualUnavailable()
    {
        var outsider = await Assert.ThrowsAsync<DomainException>(() => SendTo(Emre, MertsSpot));
        Assert.Equal(["queries.roster_mate"], _log.Calls); // kadroda olmayan için transaction bile açılmaz
        var self = await Assert.ThrowsAsync<DomainException>(() => SendTo(Ahmet, AhmetsSpot));
        _friends.Blocks.Add((Mert, Ahmet)); // Mert, Ahmet'i engellemiş: Ahmet bunu öğrenmez
        var blocked = await Assert.ThrowsAsync<DomainException>(() => SendTo(Ahmet, MertsSpot));

        Assert.Equal(
            (("participant.not_found", DomainErrorKind.NotFound), "friend.self", "friend.request_unavailable"),
            ((outsider.Code, outsider.Kind), self.Code, blocked.Code));
        Assert.Empty(_friends.Requests);
    }

    [Fact]
    public async Task FriendRequest_ToAPlayerWhoIsNoLongerActive_Is404()
    {
        _friends.Players.Remove(Mert); // askıda ya da silinmiş: kilitte etkin değil

        var error = await Assert.ThrowsAsync<DomainException>(() => SendTo(Ahmet, MertsSpot));

        Assert.Equal("participant.not_found", error.Code);
    }

    private BlockParticipantHandler Block => new(
        _matches, new BlockPlayerHandler(_friends, new FakeMatchRepository(_log, new FakeUnitOfWork(_log)), new FakeUnitOfWork(_log), new FixedTimeProvider(Now)));

    [Fact]
    public async Task Block_FromTheSpot_BlocksWithoutAReport_OutsidersGet404()
    {
        var outsider = await Assert.ThrowsAsync<DomainException>(() =>
            Block.HandleAsync(new BlockParticipantCommand(Emre, MatchId, MertsSpot), CancellationToken.None));
        Assert.Equal("participant.not_found", outsider.Code);
        Assert.False(await _friends.IsBlockedByAsync(Emre, Mert, CancellationToken.None));

        await Block.HandleAsync(new BlockParticipantCommand(Ahmet, MatchId, MertsSpot), CancellationToken.None);

        Assert.True(await _friends.IsBlockedByAsync(Ahmet, Mert, CancellationToken.None));
        Assert.Empty(_reports.Reports);
    }

    [Fact]
    public async Task Report_FindsThePlayerFromTheSpot_ThenRunsTheUsualReport()
    {
        await Report.HandleAsync(new ReportParticipantCommand(Ahmet, MatchId, MertsSpot, ReportReason.NoShow, "Gelmedi."), CancellationToken.None);

        var report = Assert.Single(_reports.Reports);
        Assert.Equal((Ahmet, Mert, "Gelmedi."), ((Guid)report.ReporterId!, report.ReportedId, report.Note));
        Assert.Equal("queries.roster_mate", _log.Calls[0]);
        Assert.True(await _friends.IsBlockedByAsync(Ahmet, Mert, CancellationToken.None)); // bildir = engelle (A8)
    }

    [Fact]
    public async Task Report_FromOutsideTheRoster_OrAnUnknownSpot_Is404_BeforeAnyTransaction()
    {
        var outsider = await Assert.ThrowsAsync<DomainException>(() =>
            Report.HandleAsync(new ReportParticipantCommand(Emre, MatchId, MertsSpot, ReportReason.NoShow, null), CancellationToken.None));
        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            Report.HandleAsync(new ReportParticipantCommand(Ahmet, MatchId, Guid.NewGuid(), ReportReason.NoShow, null), CancellationToken.None));
        var otherMatch = await Assert.ThrowsAsync<DomainException>(() =>
            Report.HandleAsync(new ReportParticipantCommand(Ahmet, Guid.NewGuid(), MertsSpot, ReportReason.NoShow, null), CancellationToken.None));

        Assert.All([outsider, unknown, otherMatch], e => Assert.Equal((DomainErrorKind.NotFound, "participant.not_found"), (e.Kind, e.Code)));
        Assert.DoesNotContain("uow.begin", _log.Calls);
        Assert.Empty(_reports.Reports);
    }

    [Fact]
    public async Task Report_OwnSpot_IsTheUsualSelf400()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Report.HandleAsync(new ReportParticipantCommand(Ahmet, MatchId, AhmetsSpot, ReportReason.Other, null), CancellationToken.None));

        Assert.Equal("report.self", error.Code);
    }

    [Fact]
    public async Task Report_KeepsTheAcquaintanceRule_AnOldMatchIs403()
    {
        _reports.Acquainted = false; // maç 30 günden eski

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Report.HandleAsync(new ReportParticipantCommand(Ahmet, MatchId, MertsSpot, ReportReason.Other, null), CancellationToken.None));

        Assert.Equal((DomainErrorKind.Forbidden, "report.not_allowed"), (error.Kind, error.Code));
    }
}
