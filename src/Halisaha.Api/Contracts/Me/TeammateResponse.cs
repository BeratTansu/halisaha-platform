using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary><c>{ playerId, displayName, position, matchesTogether, lastPlayedAt }</c>. PlayerId davet için.</summary>
public sealed record TeammateResponse(Guid PlayerId, string DisplayName, Position Position, int MatchesTogether, DateTimeOffset LastPlayedAt)
{
    public static TeammateResponse From(TeammateResult teammate) =>
        new(teammate.PlayerId, teammate.DisplayName, teammate.Position, teammate.MatchesTogether, teammate.LastPlayedAt);
}
