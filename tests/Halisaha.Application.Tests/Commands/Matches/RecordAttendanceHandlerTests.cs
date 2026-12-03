using FluentValidation;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>Toplu yoklama (Dilim 9): şekil kilitten önce, sonra kilit → her satır domain'den → commit ya da hepsi geri.</summary>
public class RecordAttendanceHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 3, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CompletedAt = StartsAt.AddHours(2);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");
    private static readonly Guid Emre = Guid.Parse("b0000000-0000-4000-8000-000000000003");
    private static readonly Guid Can = Guid.Parse("b0000000-0000-4000-8000-000000000004");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, StartsAt, 14, 0, null, StartsAt.AddDays(-1));

    public RecordAttendanceHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        foreach (var player in new[] { Mert, Emre, Can })
        {
            var request = RequestPolicy.Apply(_match, player, [], StartsAt.AddHours(-5));
            RequestPolicy.Accept(_match, request, Ahmet, StartsAt.AddHours(-4));
        }
    }

    [Fact]
    public async Task Record_MarksOnlyTheListedPlayers_TheRestStayNotRecorded_InsideTheLockedTransaction()
    {
        _match.Complete(Ahmet, CompletedAt);

        await Handler(CompletedAt.AddHours(1)).HandleAsync(Command(Ahmet, (Emre, Attendance.Present), (Mert, Attendance.Absent)), CancellationToken.None);

        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "uow.commit"], _log.Calls);
        Assert.Equal(
            (Attendance.Present, Attendance.Absent, Attendance.NotRecorded),
            (AttendanceOf(Emre), AttendanceOf(Mert), AttendanceOf(Can))); // Karar 1A: Can'ı hatırlamayan onu boş bırakır
    }

    [Fact]
    public async Task Record_AgainWithinTheWindow_CorrectsOnlyTheListedPlayer()
    {
        _match.Complete(Ahmet, CompletedAt);
        var handler = Handler(CompletedAt.AddHours(1));
        await handler.HandleAsync(Command(Ahmet, (Emre, Attendance.Present), (Mert, Attendance.Absent)), CancellationToken.None);

        await Handler(CompletedAt.AddHours(47)).HandleAsync(Command(Ahmet, (Mert, Attendance.Present)), CancellationToken.None);

        Assert.Equal((Attendance.Present, Attendance.Present), (AttendanceOf(Emre), AttendanceOf(Mert)));
    }

    [Fact]
    public async Task Record_WithAnOutsiderInTheList_Is409_AndTheTransactionRollsBack()
    {
        _match.Complete(Ahmet, CompletedAt);

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(CompletedAt.AddHours(1)).HandleAsync(Command(Ahmet, (Emre, Attendance.Present), (Guid.NewGuid(), Attendance.Absent)), CancellationToken.None));

        Assert.Equal("match.not_participant", exception.Code);
        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "uow.rollback"], _log.Calls); // gerçek geri alma: Api testi
    }

    public static TheoryData<string, AttendanceEntry?[]?> BadShapes => new()
    {
        { "null liste", null },
        { "boş liste", [] },
        { "NotRecorded atanamaz", [new AttendanceEntry(Emre, Attendance.NotRecorded)] },
        { "eksik değer", [new AttendanceEntry(Emre, null)] },
        { "tanımsız değer", [new AttendanceEntry(Emre, (Attendance)9)] },
        { "boş oyuncu", [new AttendanceEntry(Guid.Empty, Attendance.Present)] },
        { "null satır", [null] },
        { "aynı oyuncu iki kez", [new AttendanceEntry(Emre, Attendance.Present), new AttendanceEntry(Emre, Attendance.Absent)] },
        { "kapasiteden uzun", [.. Enumerable.Range(0, MatchRules.MaxCapacity + 1).Select(_ => new AttendanceEntry(Guid.NewGuid(), Attendance.Present))] },
    };

    [Theory]
    [MemberData(nameof(BadShapes))]
    public async Task Record_ABadShape_Is400_BeforeAnythingIsLocked(string because, AttendanceEntry?[]? entries)
    {
        _match.Complete(Ahmet, CompletedAt);

        await Assert.ThrowsAsync<ValidationException>(() =>
            Handler(CompletedAt.AddHours(1)).HandleAsync(new RecordAttendanceCommand(Ahmet, _match.Id, entries!), CancellationToken.None));

        Assert.True(_log.Calls.Count == 0, because);
    }

    [Fact]
    public async Task Record_ByAPlayer_Is403_TheOrganizersOwnRowIs400_UnknownMatchIs404()
    {
        _match.Complete(Ahmet, CompletedAt);
        var handler = Handler(CompletedAt.AddHours(1));

        var byMert = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(Command(Mert, (Emre, Attendance.Present)), CancellationToken.None));
        var ownRow = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(Command(Ahmet, (Ahmet, Attendance.Absent)), CancellationToken.None));
        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            handler.HandleAsync(new RecordAttendanceCommand(Ahmet, Guid.NewGuid(), [new AttendanceEntry(Emre, Attendance.Present)]), CancellationToken.None));

        Assert.Equal(("match.not_organizer", "attendance.cannot_record_organizer", "match.not_found"), (byMert.Code, ownRow.Code, unknown.Code));
        Assert.Equal(Attendance.Present, AttendanceOf(Ahmet));
    }

    [Fact]
    public async Task Record_BeforeCompletion_OrAfter48Hours_Is409()
    {
        var notCompleted = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(StartsAt.AddHours(1)).HandleAsync(Command(Ahmet, (Emre, Attendance.Present)), CancellationToken.None));
        _match.Complete(Ahmet, CompletedAt);
        var closed = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(CompletedAt + MatchRules.AttendanceWindow + TimeSpan.FromMinutes(1)).HandleAsync(Command(Ahmet, (Emre, Attendance.Present)), CancellationToken.None));

        Assert.Equal(("attendance.match_not_completed", "attendance.window_closed"), (notCompleted.Code, closed.Code));
    }

    private Attendance AttendanceOf(Guid playerId) => _match.ParticipationOf(playerId)!.Attendance;

    private RecordAttendanceCommand Command(Guid actorId, params (Guid Player, Attendance Value)[] entries) =>
        new(actorId, _match.Id, [.. entries.Select(e => new AttendanceEntry(e.Player, e.Value))]);

    private RecordAttendanceHandler Handler(DateTimeOffset now) =>
        new(new RecordAttendanceCommandValidator(), _matches, _unitOfWork, new FixedTimeProvider(now));
}
