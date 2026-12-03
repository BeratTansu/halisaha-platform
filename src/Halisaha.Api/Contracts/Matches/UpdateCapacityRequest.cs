using Halisaha.Application.Commands.Matches;

namespace Halisaha.Api.Contracts.Matches;

/// <summary><c>PUT /api/matches/{id}/capacity</c> gövdesi: yalnızca iki sayı. Organizatör ve maç route'tan ve token'dan.</summary>
public sealed record UpdateCapacityRequest(int? Capacity, int? ExternalPlayerCount)
{
    public UpdateMatchCapacityCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, Capacity, ExternalPlayerCount);
}
