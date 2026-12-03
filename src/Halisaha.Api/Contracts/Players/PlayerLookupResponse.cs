using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Players;

/// <summary><c>{ playerId, displayName, position }</c>: davet için yeterli, fazlası yok (seviye, ilçe, özet, iletişim).</summary>
public sealed record PlayerLookupResponse(Guid PlayerId, string DisplayName, Position Position)
{
    public static PlayerLookupResponse From(PlayerLookupResult player) => new(player.PlayerId, player.DisplayName, player.Position);
}
