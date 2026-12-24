using Halisaha.Application.Commands.Me;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary><c>PUT /api/me/jersey</c> gövdesi (Dilim 29): <c>{ color, number }</c>; ikisi de <c>null</c> formayı kaldırır.</summary>
public sealed record ChooseJerseyRequest(JerseyColor? Color, int? Number)
{
    public ChooseJerseyCommand ToCommand(Guid actorId) => new(actorId, Color, Number);
}

/// <summary><c>{ color, number }</c>: hazır avatar. Seçilmediyse alan <c>null</c>.</summary>
public sealed record JerseyResponse(JerseyColor Color, int Number)
{
    public static JerseyResponse? From(JerseySummary? jersey) => jersey is null ? null : new(jersey.Color, jersey.Number);
}

/// <summary><c>PUT /api/me/position</c> gövdesi (Dilim 37).</summary>
public sealed record ChoosePositionRequest(Position Position);
