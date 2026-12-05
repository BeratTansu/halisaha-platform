using Halisaha.Application.Commands.Matches;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>PUT /api/matches/{id}/lineup</c> gövdesi (Dilim 16): <c>{ formationA: "3-2-1", formationB: "2-3-1",
/// placements: [{ playerId, team: "A", line: "Defender", order: 0 }] }</c>. Bütün düzen; listede olmayan kadro oyuncusunun yerini
/// kural seçer. Rakipli maçta <c>formationB</c> yok ve herkes A'da.
/// </summary>
public sealed record ArrangeLineupRequest(string? FormationA, string? FormationB, IReadOnlyList<LineupPlacementRequest?>? Placements)
{
    public ArrangeLineupCommand ToCommand(Guid actorId, Guid matchId) => new(
        actorId,
        matchId,
        FormationA,
        FormationB,
        Placements?.Select(p => p is null ? null : new LineupPlacementEntry(p.PlayerId ?? Guid.Empty, p.Team, p.Line, p.Order)).ToList());
}

public sealed record LineupPlacementRequest(Guid? PlayerId, Team? Team, Position? Line, int? Order);
