using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>PUT /api/matches/{id}/attendance</c> gövdesi: <c>{ entries: [{ playerId, attendance: "Present" | "Absent" }] }</c>.
/// Listede olmayanın kaydı değişmez.
/// </summary>
public sealed record RecordAttendanceRequest(IReadOnlyList<AttendanceEntryRequest?>? Entries)
{
    public RecordAttendanceCommand ToCommand(Guid actorId, Guid matchId) => new(
        actorId,
        matchId,
        Entries?.Select(e => e is null ? null! : new AttendanceEntry(e.PlayerId ?? Guid.Empty, e.Attendance)).ToList());
}

public sealed record AttendanceEntryRequest(Guid? PlayerId, Attendance? Attendance);

/// <summary>
/// <c>{ editableUntil, players: [{ playerId, displayName, position, isOrganizer, attendance }] }</c>. Organizatör herkesi,
/// oyuncu yalnızca kendini görür (G3). <c>editableUntil</c>: düzeltme penceresinin sonu; maç tamamlanmadıysa <c>null</c>.
/// </summary>
public sealed record AttendanceResponse(DateTimeOffset? EditableUntil, IReadOnlyList<AttendancePlayerResponse> Players)
{
    public static AttendanceResponse From(AttendanceSheetResult sheet) => new(
        sheet.EditableUntil,
        [.. sheet.Players.Select(p => new AttendancePlayerResponse(p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.Attendance))]);
}

public sealed record AttendancePlayerResponse(Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, Attendance Attendance);
