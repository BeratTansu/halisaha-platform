using Halisaha.Application.Commands.Matches;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>PUT /api/matches/{id}/capacity</c> gövdesi: yalnızca iki sayı, <c>teamSize</c> ("kaça kaç", Dilim 16) ve
/// <c>externalPlayerCount</c>. Organizatör ve maç route'tan ve token'dan. Dilim 17: sayı yerine <c>guests:
/// [{ id, name, position }]</c> da gelebilir (Id'li olan kalır, Id'siz eklenir, listede olmayan çıkar).
/// </summary>
public sealed record UpdateCapacityRequest(int? TeamSize, int? ExternalPlayerCount, IReadOnlyList<GuestInput?>? Guests = null)
{
    public UpdateMatchCapacityCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, TeamSize, ExternalPlayerCount, Guests);
}
