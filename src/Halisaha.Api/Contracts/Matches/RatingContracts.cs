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
/// <remarks>
/// Dilim 22 (N22-8): <c>mvp: { canVote, votableUntil, myVote: { playerId, guestId }, organizerName, candidates: [{ playerId,
/// guestId, displayName }] }</c>. Adaylar iki takımdan da: "geldi" olan üyeler (sen hariç) ve +1'ler; adsız +1'de
/// <c>displayName</c> null (istemci organizatörün adıyla yazar). Kimin kime oy verdiği ve oy sayıları yok.
/// </remarks>
public sealed record RatingSheetResponse(
    bool CanRate, DateTimeOffset? RatableUntil, IReadOnlyList<RateablePlayerResponse> Players, MvpSheetResponse? Mvp)
{
    public static RatingSheetResponse From(RatingSheetResult sheet) => new(
        sheet.CanRate,
        sheet.RatableUntil,
        [.. sheet.Players.Select(p => new RateablePlayerResponse(
            p.PlayerId, p.DisplayName, p.Position, p.IsOrganizer, p.MyScore, p.PlayedLine, p.PlayedSide, p.PlayedOrder, p.Attributes ?? []))],
        sheet.Mvp is { } mvp
            ? new MvpSheetResponse(
                mvp.CanVote,
                mvp.VotableUntil,
                mvp.MyVote is { } vote ? new MvpCandidateRef(vote.PlayerId, vote.GuestId) : null,
                mvp.OrganizerName,
                [.. mvp.Candidates.Select(c => new MvpCandidateResponse(c.PlayerId, c.GuestId, c.DisplayName, c.OpponentName))],
                mvp.OpensAt)
            : null);
}

public sealed record MvpSheetResponse(
    bool CanVote, DateTimeOffset? VotableUntil, MvpCandidateRef? MyVote, string OrganizerName, IReadOnlyList<MvpCandidateResponse> Candidates,
    DateTimeOffset? OpensAt = null);

public sealed record MvpCandidateRef(Guid? PlayerId, Guid? GuestId);

/// <summary><c>opponentName</c>: rakip takımın adayıysa takımının adı (Karar 42-7), kendi takımımda null.</summary>
public sealed record MvpCandidateResponse(Guid? PlayerId, Guid? GuestId, string? DisplayName, string? OpponentName = null);

/// <summary><c>POST /api/matches/{id}/mvp-vote</c> gövdesi (Dilim 22): <c>{ playerId }</c> ya da <c>{ guestId }</c>, tam biri.</summary>
public sealed record MvpVoteRequest(Guid? PlayerId, Guid? GuestId)
{
    public Halisaha.Application.Commands.Mvp.VoteMvpCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, PlayerId, GuestId);
}

public sealed record RateablePlayerResponse(
    Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, int? MyScore,
    Position? PlayedLine, PlayingSide? PlayedSide, int? PlayedOrder, IReadOnlyList<PlayerAttribute> Attributes);
