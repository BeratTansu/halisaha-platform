using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>Yoklamayı kim görür (G3): organizatör herkesi, oyuncu yalnızca kendini, dışarıdaki kimseyi.</summary>
public class GetAttendanceHandlerTests
{
    private static readonly Guid MatchId = Guid.NewGuid();
    private static readonly Guid Ahmet = Guid.NewGuid();
    private static readonly Guid Mert = Guid.NewGuid();
    private static readonly Guid Emre = Guid.NewGuid();
    private static readonly DateTimeOffset CompletedAt = new(2026, 12, 3, 19, 0, 0, TimeSpan.Zero);

    private readonly FakeMatchQueries _queries = new() { AttendanceMatchId = MatchId };

    public GetAttendanceHandlerTests()
    {
        _queries.Attendance = new MatchAttendanceSnapshot(Ahmet, MatchStatus.Completed, CompletedAt,
        [
            new AttendanceRowResult(Ahmet, "Ahmet Y.", Position.Midfielder, true, Attendance.Present),
            new AttendanceRowResult(Mert, "Mert K.", Position.Forward, false, Attendance.Absent),
            new AttendanceRowResult(Emre, "Emre K.", Position.Defender, false, Attendance.Present),
        ]);
    }

    [Fact]
    public async Task TheOrganizer_SeesTheWholeRoster_AndWhenTheWindowCloses()
    {
        var sheet = await Handle(Ahmet);

        Assert.Equal([Ahmet, Mert, Emre], sheet.Players.Select(p => p.PlayerId));
        Assert.Equal(CompletedAt + MatchRules.AttendanceWindow, sheet.EditableUntil);
    }

    [Fact]
    public async Task APlayer_SeesOnlyHisOwnRow_NotWhoElseDidNotCome()
    {
        var sheet = await Handle(Emre);

        var row = Assert.Single(sheet.Players);
        Assert.Equal((Emre, Attendance.Present), (row.PlayerId, row.Attendance)); // Mert'in "gelmedi"si Emre'ye gitmez
    }

    [Fact]
    public async Task SomeoneOutsideTheRoster_Is403_AndAnUnknownMatchIs404()
    {
        var outsider = await Assert.ThrowsAsync<DomainException>(() => Handle(Guid.NewGuid()));
        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            new GetAttendanceHandler(_queries).HandleAsync(new GetAttendanceQuery(Ahmet, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(("attendance.not_participant", "match.not_found"), (outsider.Code, unknown.Code));
    }

    [Theory]
    [InlineData(MatchStatus.Open)]
    [InlineData(MatchStatus.Cancelled)]
    public async Task AMatchThatIsNotCompleted_HasNoEditableUntil(MatchStatus status)
    {
        _queries.Attendance = _queries.Attendance! with { Status = status, CompletedAt = null };

        Assert.Null((await Handle(Ahmet)).EditableUntil);
    }

    private Task<AttendanceSheetResult> Handle(Guid actorId) =>
        new GetAttendanceHandler(_queries).HandleAsync(new GetAttendanceQuery(actorId, MatchId), CancellationToken.None);
}
