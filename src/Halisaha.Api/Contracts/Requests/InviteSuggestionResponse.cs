using Halisaha.Application.Queries.Suggestions;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Api.Contracts.Requests;

/// <summary>
/// <c>{ playerId, displayName, position, matchesTogether, lastPlayedAt, reasons }</c>: birlikte oynadıklarım satırı + organizatöre
/// gösterilebilen gerekçeler (bugün yalnızca <c>GoalkeeperNeeded</c>). Seviye, ilçe, alışkanlık dönmez.
/// </summary>
public sealed record InviteSuggestionResponse(
    Guid PlayerId, string DisplayName, Position Position, int MatchesTogether, DateTimeOffset LastPlayedAt, IReadOnlyList<FitReason> Reasons)
{
    public static InviteSuggestionResponse From(InviteSuggestionResult suggestion) => new(
        suggestion.Teammate.PlayerId,
        suggestion.Teammate.DisplayName,
        suggestion.Teammate.Position,
        suggestion.Teammate.MatchesTogether,
        suggestion.Teammate.LastPlayedAt,
        suggestion.Reasons);
}
