using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Admin;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Admin;

/// <summary>
/// Dilim 26 Parti 2: admin Mert'i askıya alır. Mert'in açtığı yarınki maç iptal olur, Emre'nin maçından çıkar, hakkındaki iki açık
/// bildirim incelendi olur, bütün oturumları kapanır. Sıra: not (400) → kilit → 404/409 → önizleme → maç kilitleri → kural → kayıt.
/// </summary>
public class SuspendUserHandlerTests
{
    private static readonly Guid Admin = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Emre = Guid.Parse("6b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly Guid Ahmet = Guid.Parse("7c3d4e5f-6a7b-4c8d-0e9f-1a2b3c4d5e6f");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeAccountDeletionQueries _deletions;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchRequestRepository _requests;
    private readonly FakePlayerProfileRepository _profiles;
    private readonly FakeReportStore _reports = new();
    private readonly FakeSuspensionStore _suspensions;
    private readonly FakeRefreshTokenStore _sessions;
    private readonly FakeSuspensionMailer _mailer;
    private readonly FakeAdminActionLog _actions;
    private readonly PlayerProfile _mert = new(Mert, Position.Forward, 34023);

    public SuspendUserHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _deletions = new FakeAccountDeletionQueries(_log, _unitOfWork);
        _matches = new FakeMatchRepository(_log, _unitOfWork);
        _requests = new FakeMatchRequestRepository(_log, _unitOfWork);
        _profiles = new FakePlayerProfileRepository(_log, _unitOfWork);
        _suspensions = new FakeSuspensionStore(_log, _unitOfWork);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
        _mailer = new FakeSuspensionMailer(_log);
        _actions = new FakeAdminActionLog(_unitOfWork);
        _profiles.Stored[Mert] = _mert;
        _suspensions.Contacts[Mert] = new("mert@example.test", "Mert");
    }

    private SuspendUserHandler Handler => new(
        _profiles, _deletions, _matches, _requests, _reports, _suspensions, _sessions, _mailer, _unitOfWork, new FixedTimeProvider(Now), _actions,
        new Halisaha.Application.Commands.Squads.SquadDepartures(new FakeSquadRepository()));

    private Task<SuspendUserResult> Suspend(string? note = "İki bildirim, küfür.") =>
        Handler.HandleAsync(new SuspendUserCommand(Admin, Mert, note), CancellationToken.None);

    [Fact]
    public async Task Suspend_IsRecorded_WithTheMemberButNotTheNote()
    {
        await Suspend();

        var action = Assert.Single(_actions.Added);
        Assert.Equal((AdminActionType.MemberSuspended, Admin, (Guid?)Mert, (string?)null), (action.Type, action.AdminId, action.UserId, action.Detail));
    }

    private static Match OrganizedBy(Guid organizer) =>
        Match.Create(organizer, venueId: 1, MatchType.Mixed, Now.AddDays(1), 14, 0, null, Now.AddMinutes(-5));

    private static Report About(Guid reporter, Guid reported) =>
        ReportPolicy.Create(reporter, reported, ReportReason.Harassment, null, true, false, 0, Now.AddDays(-1));

    [Fact]
    public async Task EverythingHappensInOneTransaction_ProfileLockFirst()
    {
        await Suspend();

        Assert.Equal(
            ["uow.begin", "profiles.lock (in transaction)", "deletions.preview (in transaction)", "matches.lock_many (in transaction)",
             "requests.pending_of_player (in transaction)", "profiles.get (in transaction)", "suspensions.add (in transaction)",
             "sessions.end_all (in transaction)", "suspensions.contact (in transaction)", "uow.commit", "mailer.send Suspended"],
            _log.Calls);
        Assert.True(_mert.IsSuspended);
        Assert.Equal(Mert, _sessions.EndedAllFor);
        Assert.Equal(("mert@example.test", "Mert"), (_mailer.Sent.Single().Contact.Email, _mailer.Sent.Single().Contact.FirstName));
    }

    [Fact]
    public async Task ARolledBackSuspension_SendsNoMail()
    {
        _sessions.FailEndAll = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => Suspend());

        Assert.Contains("uow.rollback", _log.Calls);
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task UpcomingMatches_FollowTheAccountDeletionRule_AndTheReportsBecomeTheBasis()
    {
        var mine = OrganizedBy(Mert);
        var emres = OrganizedBy(Emre);
        var joined = RequestPolicy.Apply(emres, Mert, [], Now.AddMinutes(-2));
        RequestPolicy.Accept(emres, joined, Emre, Now.AddMinutes(-1));
        _matches.Many.AddRange([mine, emres]);
        _deletions.Preview = new DeletionPreview(
            [new DeletionMatch(mine.Id, mine.StartsAt, "Kartal Arena", 0)],
            [new DeletionMatch(emres.Id, emres.StartsAt, "Pendik Spor", 1)], [], 0);
        var fromAhmet = About(Ahmet, Mert);
        var fromEmre = About(Emre, Mert);
        var aboutEmre = About(Ahmet, Emre);
        _reports.Reports.AddRange([fromAhmet, fromEmre, aboutEmre]);

        var result = await Suspend();

        Assert.Equal(new SuspendUserResult(CancelledMatches: 1, LeftMatches: 1, ReviewedReports: 2), result);
        Assert.Equal((MatchStatus.Cancelled, false), (mine.Status, emres.IsParticipant(Mert)));
        Assert.Equal(new[] { mine.Id, emres.Id }.Order(), _matches.LockedMany.Single().Order());
        var record = Assert.Single(_suspensions.Added);
        Assert.Equal((Mert, (Guid?)Admin, "İki bildirim, küfür."), (record.UserId, record.SuspendedById, record.Note));
        Assert.Equal(new[] { fromAhmet.Id, fromEmre.Id }.Order(), record.ReportIds);
        Assert.Null(aboutEmre.ReviewedAt);
    }

    [Theory]
    [InlineData(null, "suspension.note_required")]
    [InlineData("   ", "suspension.note_required")]
    public async Task AMissingNote_Is400_BeforeAnythingIsRead(string? note, string code)
    {
        _profiles.Stored.Clear();

        var exception = await Assert.ThrowsAsync<DomainException>(() => Suspend(note));

        Assert.Equal((DomainErrorKind.Validation, code), (exception.Kind, exception.Code));
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task ATooLongNote_Is400_BeforeAnythingIsRead()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() => Suspend(new string('x', SuspensionPolicy.MaxNoteLength + 1)));

        Assert.Equal("suspension.note_too_long", exception.Code);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task NoProfile_Is404() // admin, ya da böyle bir kullanıcı yok
    {
        _profiles.Stored.Clear();

        var exception = await Assert.ThrowsAsync<DomainException>(() => Suspend());

        Assert.Equal((DomainErrorKind.NotFound, "player.not_found"), (exception.Kind, exception.Code));
        Assert.Equal(["uow.begin", "profiles.lock (in transaction)", "uow.rollback"], _log.Calls);
    }

    [Fact]
    public async Task AlreadySuspended_Is409_RightAfterTheLock()
    {
        SuspensionPolicy.Suspend(_mert, Admin, "İlk.", [], Now.AddDays(-1));

        var exception = await Assert.ThrowsAsync<DomainException>(() => Suspend());

        Assert.Equal((DomainErrorKind.Conflict, "suspension.already_active"), (exception.Kind, exception.Code));
        Assert.Equal(["uow.begin", "profiles.lock (in transaction)", "uow.rollback"], _log.Calls);
        Assert.Empty(_suspensions.Added);
    }

    [Fact]
    public async Task Deleted_Is409()
    {
        _mert.MarkDeleted(Now.AddDays(-1));

        var exception = await Assert.ThrowsAsync<DomainException>(() => Suspend());

        Assert.Equal((DomainErrorKind.Conflict, "profile.deleted"), (exception.Kind, exception.Code));
        Assert.Null(_sessions.EndedAllFor);
    }

    [Fact]
    public async Task Preview_CountsReportsAndMatches_WithoutChangingAnything()
    {
        _suspensions.Subjects[Mert] = new SuspensionSubject(Mert, "Mert Kaya", false, false, 2);
        _deletions.Preview = new DeletionPreview(
            [new DeletionMatch(Guid.NewGuid(), Now.AddDays(1), "Kartal Arena", 3)],
            [new DeletionMatch(Guid.NewGuid(), Now.AddDays(2), "Pendik Spor", 5), new DeletionMatch(Guid.NewGuid(), Now.AddDays(3), "Tuzla", 2)],
            [], 7);

        var preview = await new GetSuspensionPreviewHandler(_suspensions, _deletions, new FixedTimeProvider(Now))
            .HandleAsync(new GetSuspensionPreviewQuery(Mert), CancellationToken.None);

        Assert.Equal(new SuspensionPreview(Mert, "Mert Kaya", 2, 1, 2), preview);
        Assert.Equal(["deletions.preview (outside transaction)"], _log.Calls);
    }

    [Theory]
    [InlineData(false, false, false, "player.not_found")]
    [InlineData(true, true, false, "profile.deleted")]
    [InlineData(true, false, true, "suspension.already_active")]
    public async Task Preview_Refuses(bool exists, bool deleted, bool suspended, string code)
    {
        if (exists)
        {
            _suspensions.Subjects[Mert] = new SuspensionSubject(Mert, "Mert Kaya", deleted, suspended, 0);
        }

        var exception = await Assert.ThrowsAsync<DomainException>(() => new GetSuspensionPreviewHandler(_suspensions, _deletions, new FixedTimeProvider(Now))
            .HandleAsync(new GetSuspensionPreviewQuery(Mert), CancellationToken.None));

        Assert.Equal(code, exception.Code);
        Assert.Empty(_log.Calls);
    }
}
