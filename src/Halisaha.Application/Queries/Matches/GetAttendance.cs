using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>Bir oyuncunun yoklama satırı. PlayerId, organizatörün PUT listesini kurabilmesi için var.</summary>
public sealed record AttendanceRowResult(Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, Attendance Attendance);

/// <summary>Veritabanından gelen ham hâl: bütün kadro. Kime ne gösterileceğine handler karar verir.</summary>
public sealed record MatchAttendanceSnapshot(Guid OrganizerUserId, MatchStatus Status, DateTimeOffset? CompletedAt, IReadOnlyList<AttendanceRowResult> Players);

/// <summary>Kullanıcının gördüğü: düzeltme penceresinin sonu (tamamlanmadıysa <c>null</c>) ve görebildiği satırlar.</summary>
public sealed record AttendanceSheetResult(DateTimeOffset? EditableUntil, IReadOnlyList<AttendanceRowResult> Players);

public sealed record GetAttendanceQuery(Guid ActorId, Guid MatchId);

/// <summary>
/// G3: ham "gelmedi" kaydını yalnızca organizatör ve oyuncunun kendisi görür. Organizatör bütün kadroyu, kadrodaki
/// oyuncu yalnızca kendi satırını alır; kadroda olmayan 403 <c>attendance.not_participant</c>. Maç yoksa 404.
/// </summary>
public sealed class GetAttendanceHandler(IMatchQueries matches)
{
    public async Task<AttendanceSheetResult> HandleAsync(GetAttendanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var snapshot = await matches.GetAttendanceAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();

        IReadOnlyList<AttendanceRowResult> visible = snapshot.OrganizerUserId == query.ActorId
            ? snapshot.Players
            : [.. snapshot.Players.Where(p => p.PlayerId == query.ActorId)];

        if (visible.Count == 0)
        {
            throw AttendanceErrors.NotParticipant();
        }

        var editableUntil = snapshot is { Status: MatchStatus.Completed, CompletedAt: { } completedAt }
            ? completedAt + MatchRules.AttendanceWindow
            : (DateTimeOffset?)null;

        return new AttendanceSheetResult(editableUntil, visible);
    }
}
