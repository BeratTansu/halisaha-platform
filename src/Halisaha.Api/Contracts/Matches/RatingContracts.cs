using Halisaha.Application.Commands.Ratings;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Matches;

/// <summary><c>POST /api/matches/{id}/ratings</c> gövdesi: <c>{ rateeId, score }</c>. Puanlayan token'dan.</summary>
public sealed record RatePlayerRequest(Guid? RateeId, int? Score)
{
    public RatePlayerCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, RateeId, Score);
}

/// <summary>Yeni puanın Id'si. Tek bir puanı okuyan endpoint yok (YAGNI): Location yok.</summary>
public sealed record RatingCreatedResponse(Guid Id);

/// <summary>
/// <c>{ canRate, ratableUntil, players: [{ playerId, displayName, position, isOrganizer, myScore }] }</c>. Listede yalnızca
/// "geldi" olanlar; <c>myScore</c> senin verdiğin (vermediysen null). Sana verilen puanlar burada yok (G4).
/// </summary>
public sealed record RatingSheetResponse(bool CanRate, DateTimeOffset? RatableUntil, IReadOnlyList<RateablePlayerResponse> Players)
{
    public static RatingSheetResponse From(RatingSheetResult sheet) => new(
        sheet.CanRate,
        sheet.RatableUntil,
        [.. sheet.Players.Select(p => new RateablePlayerResponse(p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.MyScore))]);
}

public sealed record RateablePlayerResponse(Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, int? MyScore);
