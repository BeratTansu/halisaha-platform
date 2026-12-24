using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Requests;

/// <summary>
/// Başvuru, geri çekme ve başvuru listesi sahte port'larla: kilit protokolünün sırası (kilit ilk okuma, hepsi tek
/// transaction'da), 404'ler ve domain hatalarının olduğu gibi geçmesi. Gerçek kilit Infrastructure testlerinde.
/// </summary>
public class RequestHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("a0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("a0000000-0000-4000-8000-000000000002");
    private static readonly Guid Emre = Guid.Parse("a0000000-0000-4000-8000-000000000003");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeUserQueries _users = new();
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchRequestRepository _requests;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 14, 2, null, Now.AddDays(-1));

    public RequestHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _requests = new FakeMatchRequestRepository(_log, _unitOfWork);
    }

    // ---- başvuru ----

    [Fact]
    public async Task Apply_LocksFirst_ThenReadsHistory_ThenAdds_InOneTransaction()
    {
        var id = await Apply().HandleAsync(new ApplyToMatchCommand(Mert, _match.Id), CancellationToken.None);

        Assert.Equal(
            ["uow.begin", "matches.lock (in transaction)", "requests.history (in transaction)", "requests.add (in transaction)", "uow.commit"],
            _log.Calls);
        var request = Assert.Single(_requests.Added);
        Assert.Equal((id, Mert, RequestType.Application, RequestStatus.Pending), (request.Id, request.PlayerId, request.Type, request.Status));
        Assert.Equal(Now, request.CreatedAt);
    }

    [Fact]
    public async Task Apply_WithoutProfile_Is403_BeforeAnythingIsLocked()
    {
        _users.HasPlayerProfile = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Apply().HandleAsync(new ApplyToMatchCommand(Mert, _match.Id), CancellationToken.None));

        Assert.Equal("match.player_profile_required", exception.Code);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task Apply_UnknownMatch_Is404_AndRollsBack()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Apply().HandleAsync(new ApplyToMatchCommand(Mert, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(("match.not_found", DomainErrorKind.NotFound), (exception.Code, exception.Kind));
        Assert.Equal("uow.rollback", _log.Calls[^1]);
        Assert.Empty(_requests.Added);
    }

    [Fact]
    public async Task Apply_DomainRulesComeThrough_PendingExistsAndOrganizerAlreadyIn()
    {
        _requests.Stored.Add(RequestPolicy.Apply(_match, Mert, [], Now));

        var twice = await Assert.ThrowsAsync<DomainException>(() =>
            Apply().HandleAsync(new ApplyToMatchCommand(Mert, _match.Id), CancellationToken.None));
        var organizer = await Assert.ThrowsAsync<DomainException>(() =>
            Apply().HandleAsync(new ApplyToMatchCommand(Ahmet, _match.Id), CancellationToken.None));

        Assert.Equal("request.pending_exists", twice.Code);
        Assert.Equal("match.already_participant", organizer.Code);
        Assert.Empty(_requests.Added);
    }

    [Fact]
    public async Task Apply_ToAFullMatch_IsAllowed() // Dilim 8 kararı A
    {
        var full = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 2, 1, null, Now.AddDays(-1)); // organizatör + 1 = dolu
        _matches.Stored = full;

        await Apply().HandleAsync(new ApplyToMatchCommand(Mert, full.Id), CancellationToken.None);

        Assert.True(full.IsFull);
        Assert.Single(_requests.Added);
    }

    // ---- geri çekme ----

    [Fact]
    public async Task Withdraw_ByTheApplicant_ClosesTheRequest_AfterTheLock()
    {
        var request = StorePendingApplication(Mert);

        await Withdraw().HandleAsync(new WithdrawRequestCommand(Mert, _match.Id, request.Id), CancellationToken.None);

        Assert.Equal(RequestStatus.Withdrawn, request.Status);
        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "requests.get (in transaction)", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task Withdraw_BySomeoneElse_Is403_EvenTheOrganizer()
    {
        var request = StorePendingApplication(Mert);

        var byEmre = await Assert.ThrowsAsync<DomainException>(() =>
            Withdraw().HandleAsync(new WithdrawRequestCommand(Emre, _match.Id, request.Id), CancellationToken.None));
        var byAhmet = await Assert.ThrowsAsync<DomainException>(() =>
            Withdraw().HandleAsync(new WithdrawRequestCommand(Ahmet, _match.Id, request.Id), CancellationToken.None));

        Assert.Equal(["request.not_creator", "request.not_creator"], new[] { byEmre.Code, byAhmet.Code });
        Assert.Equal(RequestStatus.Pending, request.Status);
    }

    [Fact]
    public async Task Withdraw_UnknownRequest_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Withdraw().HandleAsync(new WithdrawRequestCommand(Mert, _match.Id, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(("request.not_found", DomainErrorKind.NotFound), (exception.Code, exception.Kind));
    }

    [Fact]
    public async Task Withdraw_Twice_Is409_NotPending()
    {
        var request = StorePendingApplication(Mert);
        await Withdraw().HandleAsync(new WithdrawRequestCommand(Mert, _match.Id, request.Id), CancellationToken.None);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Withdraw().HandleAsync(new WithdrawRequestCommand(Mert, _match.Id, request.Id), CancellationToken.None));

        Assert.Equal("request.not_pending", exception.Code);
    }

    // ---- kabul ve ret ----

    [Fact]
    public async Task Accept_ByTheOrganizer_PutsThePlayerInTheRoster_AndClosesTheRequest()
    {
        var request = StorePendingApplication(Mert);

        await Accept().HandleAsync(new RespondToRequestCommand(Ahmet, _match.Id, request.Id), CancellationToken.None);

        Assert.True(_match.IsParticipant(Mert));
        Assert.Equal(RequestStatus.Accepted, request.Status);
        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "requests.get (in transaction)", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task Accept_BySomeoneElse_Is403_AndNothingChanges()
    {
        var request = StorePendingApplication(Mert);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Accept().HandleAsync(new RespondToRequestCommand(Mert, _match.Id, request.Id), CancellationToken.None));

        Assert.Equal("request.not_responder", exception.Code);
        Assert.False(_match.IsParticipant(Mert));
        Assert.Equal(RequestStatus.Pending, request.Status);
    }

    [Fact]
    public async Task Accept_OnAFullMatch_Is409_AndTheApplicationKeepsWaiting()
    {
        var full = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 2, 1, null, Now.AddDays(-1));
        _matches.Stored = full;
        var request = RequestPolicy.Apply(full, Mert, [], Now);
        _requests.Stored.Add(request);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Accept().HandleAsync(new RespondToRequestCommand(Ahmet, full.Id, request.Id), CancellationToken.None));

        Assert.Equal("match.full", exception.Code);
        Assert.Equal(RequestStatus.Pending, request.Status); // yer açılınca tekrar kabul edilebilir
        Assert.Equal("uow.rollback", _log.Calls[^1]);
    }

    [Fact]
    public async Task Reject_ClosesTheRequest_AndTheSameDirectionCannotBeSentAgain()
    {
        var request = StorePendingApplication(Mert);

        await Reject().HandleAsync(new RespondToRequestCommand(Ahmet, _match.Id, request.Id), CancellationToken.None);
        var again = await Assert.ThrowsAsync<DomainException>(() =>
            Apply().HandleAsync(new ApplyToMatchCommand(Mert, _match.Id), CancellationToken.None));

        Assert.Equal(RequestStatus.Rejected, request.Status);
        Assert.False(_match.IsParticipant(Mert));
        Assert.Equal("request.rejected_before", again.Code);
    }

    [Fact]
    public async Task Reject_UnknownRequest_Is404_AndByThePlayer_Is403()
    {
        var request = StorePendingApplication(Mert);

        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            Reject().HandleAsync(new RespondToRequestCommand(Ahmet, _match.Id, Guid.NewGuid()), CancellationToken.None));
        var byMert = await Assert.ThrowsAsync<DomainException>(() =>
            Reject().HandleAsync(new RespondToRequestCommand(Mert, _match.Id, request.Id), CancellationToken.None));

        Assert.Equal(("request.not_found", "request.not_responder"), (unknown.Code, byMert.Code));
    }

    // ---- organizatörün listesi ----

    [Fact]
    public async Task List_TheOrganizerSeesIt_WithEachApplicantsSummary_FromOneStatsCall()
    {
        var queries = new FakeMatchRequestQueries { OrganizerId = Ahmet };
        var emre = Guid.NewGuid();
        queries.Pending.Add(new PendingApplicationResult(Guid.NewGuid(), RequestType.Application, Mert, "Mert K.", Position.Forward, 4, Now, null));
        queries.Pending.Add(new PendingApplicationResult(Guid.NewGuid(), RequestType.Application, emre, "Emre K.", Position.Defender, 3, Now, null));
        var stats = new FakePlayerStatsQueries();
        stats.Snapshots[emre] = new PlayerStatsSnapshot(12, 4.1666, [.. Enumerable.Repeat(Attendance.Present, 9), Attendance.Absent]);
        stats.Snapshots[Mert] = new PlayerStatsSnapshot(2, 5.0, [Attendance.Present, Attendance.Absent]);

        var list = await new ListPendingApplicationsHandler(queries, stats).HandleAsync(new ListPendingApplicationsQuery(Ahmet, _match.Id), CancellationToken.None);

        Assert.Equal(1, stats.Calls);
        Assert.Equal([Mert, emre], stats.ReceivedIds!);
        Assert.Equal(("Mert K.", (RatingSummary?)null, (ReliabilitySummary?)null), (list[0].PlayerDisplayName, list[0].Stats!.Rating, list[0].Stats!.Reliability));
        Assert.Equal((new RatingSummary(4.2, 12), new ReliabilitySummary(9, 10)), (list[1].Stats!.Rating, list[1].Stats!.Reliability));
    }

    [Fact]
    public async Task List_AnyoneElse_Is403_AndTheListIsNeverRead()
    {
        var queries = new FakeMatchRequestQueries { OrganizerId = Ahmet };

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new ListPendingApplicationsHandler(queries, new FakePlayerStatsQueries()).HandleAsync(new ListPendingApplicationsQuery(Mert, _match.Id), CancellationToken.None));

        Assert.Equal(("match.not_organizer", DomainErrorKind.Forbidden), (exception.Code, exception.Kind));
        Assert.False(queries.ListWasRead);
    }

    [Fact]
    public async Task List_UnknownMatch_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new ListPendingApplicationsHandler(new FakeMatchRequestQueries(), new FakePlayerStatsQueries()).HandleAsync(
                new ListPendingApplicationsQuery(Ahmet, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("match.not_found", exception.Code);
    }

    [Fact]
    public async Task Apply_WithoutAChosenPosition_Is409_AndNothingIsWritten() // Dilim 37
    {
        _users.NeedsPosition = true;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Apply().HandleAsync(new ApplyToMatchCommand(Mert, _match.Id), CancellationToken.None));

        Assert.Equal(("profile.position_required", DomainErrorKind.Conflict), (exception.Code, exception.Kind));
        Assert.Empty(_requests.Added);
    }

    [Fact]
    public async Task AcceptingAnInvitation_WithoutAChosenPosition_Is409_AndTheInvitationWaits() // Dilim 37
    {
        _users.NeedsPosition = true;
        var invitation = RequestPolicy.Invite(_match, Ahmet, Mert, [], 0, Now);
        _requests.Stored.Add(invitation);

        var exception = await Assert.ThrowsAsync<DomainException>(() => Accept().HandleAsync(new RespondToRequestCommand(Mert, _match.Id, invitation.Id), CancellationToken.None));

        Assert.Equal("profile.position_required", exception.Code);
        Assert.Equal((RequestStatus.Pending, false), (invitation.Status, _match.IsParticipant(Mert)));
    }

    private MatchRequest StorePendingApplication(Guid playerId)
    {
        var request = RequestPolicy.Apply(_match, playerId, [], Now);
        _requests.Stored.Add(request);
        return request;
    }

    private ApplyToMatchHandler Apply() => new(_users, _matches, _requests, _unitOfWork, new FixedTimeProvider(Now));

    private AcceptRequestHandler Accept() => new(_matches, _requests, _unitOfWork, new FixedTimeProvider(Now), _users);

    private RejectRequestHandler Reject() => new(_matches, _requests, _unitOfWork, new FixedTimeProvider(Now));

    private WithdrawRequestHandler Withdraw() => new(_matches, _requests, _unitOfWork, new FixedTimeProvider(Now));
}
