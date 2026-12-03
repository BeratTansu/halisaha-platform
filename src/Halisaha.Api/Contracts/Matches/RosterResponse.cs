using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>{ players: [{ displayName, position, isOrganizer }], externalPlayerCount }</c>. Herkes "Ad S."; Id, seviye,
/// iletişim yok. Dışarıdan gelenlerin yalnızca sayısı var: platform üyesi değiller, adları da yok.
/// </summary>
public sealed record RosterResponse(IReadOnlyList<RosterPlayerResponse> Players, int ExternalPlayerCount)
{
    public static RosterResponse From(MatchRosterResult roster) => new(
        [.. roster.Players.Select(p => new RosterPlayerResponse(p.DisplayName, p.Position, p.IsOrganizer))],
        roster.ExternalPlayerCount);
}

public sealed record RosterPlayerResponse(string DisplayName, Position Position, bool IsOrganizer);
