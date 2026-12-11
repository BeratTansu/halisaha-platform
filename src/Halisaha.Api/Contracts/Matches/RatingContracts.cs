using Halisaha.Application.Commands.Ratings;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>POST /api/matches/{id}/ratings</c> gövdesi: <c>{ rateeId, score, attributes: [{ attribute, value, changed }] }</c>. Puanlayan
/// token'dan. Dilim 22: <c>attributes</c> puan sayfasının o oyuncu için verdiği liste (kaleciye yalnızca Goalkeeping); oynanan
/// kadrosu olmayan eski maçta boş.
/// </summary>
public sealed record RatePlayerRequest(Guid? RateeId, int? Score, IReadOnlyList<AttributeRatingEntry?>? Attributes = null)
{
    public RatePlayerCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, RateeId, Score, Attributes);
}

/// <summary>Yeni puanın Id'si. Tek bir puanı okuyan endpoint yok (YAGNI): Location yok.</summary>
public sealed record RatingCreatedResponse(Guid Id);

/// <summary>
/// <c>{ canRate, ratableUntil, players: [{ playerId, displayName, position, isOrganizer, myScore }] }</c>. Listede yalnızca
/// "geldi" olanlar; <c>myScore</c> senin verdiğin (vermediysen null). Sana verilen puanlar burada yok (G4).
/// Dilim 22: yalnızca kendi takımın (oynanan kadrosu olan maçta), "az puan alan" sırasıyla; her oyuncuda bu maçtaki rolü
/// (<c>playedLine</c>, <c>playedSide</c>, <c>playedOrder</c>; eski maçta null) ve puanlanacak <c>attributes</c>.
/// </summary>
public sealed record RatingSheetResponse(bool CanRate, DateTimeOffset? RatableUntil, IReadOnlyList<RateablePlayerResponse> Players)
{
    public static RatingSheetResponse From(RatingSheetResult sheet) => new(
        sheet.CanRate,
        sheet.RatableUntil,
        [.. sheet.Players.Select(p => new RateablePlayerResponse(
            p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.MyScore, p.PlayedLine, p.PlayedSide, p.PlayedOrder, p.Attributes ?? []))]);
}

public sealed record RateablePlayerResponse(
    Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, int? MyScore,
    Position? PlayedLine, PlayingSide? PlayedSide, int? PlayedOrder, IReadOnlyList<PlayerAttribute> Attributes);
