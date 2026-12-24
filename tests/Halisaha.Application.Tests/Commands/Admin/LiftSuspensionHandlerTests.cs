using Halisaha.Application.Commands.Admin;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Admin;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Tests.Commands.Admin;

/// <summary>Dilim 26 Parti 2 (D7): admin Mert'in askısını kaldırır; liste ve saklama temizliği.</summary>
public class LiftSuspensionHandlerTests
{
    private static readonly Guid Admin = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakePlayerProfileRepository _profiles;
    private readonly FakeSuspensionStore _suspensions;
    private readonly FakeSuspensionMailer _mailer;
    private readonly FakeAdminActionLog _actions;
    private readonly PlayerProfile _mert = new(Mert, Position.Forward, 34023);

    public LiftSuspensionHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _profiles = new FakePlayerProfileRepository(_log, _unitOfWork);
        _suspensions = new FakeSuspensionStore(_log, _unitOfWork);
        _mailer = new FakeSuspensionMailer(_log);
        _actions = new FakeAdminActionLog(_unitOfWork);
        _profiles.Stored[Mert] = _mert;
        _suspensions.Contacts[Mert] = new("mert@example.test", "Mert");
    }

    private Task Lift() =>
        new LiftSuspensionHandler(_profiles, _suspensions, _mailer, _unitOfWork, new FixedTimeProvider(Now), _actions)
            .HandleAsync(new LiftSuspensionCommand(Admin, Mert), CancellationToken.None);

    [Fact]
    public async Task Lift_RestoresTheProfile_AndClosesTheRecord_InOneTransaction()
    {
        var record = SuspensionPolicy.Suspend(_mert, Admin, "x", [], Now.AddDays(-3));
        _suspensions.Added.Add(record);

        await Lift();

        Assert.Equal((AdminActionType.SuspensionLifted, (Guid?)Mert), (_actions.Added.Single().Type, _actions.Added.Single().UserId));
        Assert.Equal(
            ["uow.begin", "profiles.lock (in transaction)", "profiles.get (in transaction)", "suspensions.get_active (in transaction)",
             "suspensions.contact (in transaction)", "uow.commit", "mailer.send Lifted"],
            _log.Calls);
        Assert.True(_mert.IsActive);
        Assert.Equal((Now, (Guid?)Admin), (record.LiftedAt!.Value, record.LiftedById));
    }

    [Fact]
    public async Task NotSuspended_Is409()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(Lift);

        Assert.Equal((DomainErrorKind.Conflict, "suspension.not_active"), (exception.Kind, exception.Code));
        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task NoProfile_Is404_RightAfterTheLock()
    {
        _profiles.Stored.Clear();

        var exception = await Assert.ThrowsAsync<DomainException>(Lift);

        Assert.Equal((DomainErrorKind.NotFound, "player.not_found"), (exception.Kind, exception.Code));
        Assert.Equal(["uow.begin", "profiles.lock (in transaction)", "uow.rollback"], _log.Calls);
    }

    [Fact]
    public async Task List_AsksForAtMost200()
    {
        _suspensions.Listed.Add(new ActiveSuspensionResult(Mert, "Mert Kaya", Now, "Yönetici Bir", "x", 2));

        var listed = await new ListSuspensionsHandler(_suspensions).HandleAsync(new ListSuspensionsQuery(), CancellationToken.None);

        Assert.Equal((1, (int?)ListSuspensionsHandler.MaxListed), (listed.Count, _suspensions.ListedTake));
    }

    [Fact]
    public async Task Cleanup_DeletesRecordsLiftedMoreThanAYearAgo()
    {
        var friends = new FakeFriendStore(new CallLog());

        await new CleanUpFriendDataHandler(friends, new FakeReportStore(), _suspensions, new FixedTimeProvider(Now)).HandleAsync(CancellationToken.None);

        Assert.Equal(Now - SuspensionPolicy.RetentionAfterLift, _suspensions.DeletedLiftedBefore);
        Assert.Equal(TimeSpan.FromDays(365), SuspensionPolicy.RetentionAfterLift);
    }
}
