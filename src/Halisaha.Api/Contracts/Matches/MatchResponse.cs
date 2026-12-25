using Halisaha.Api.Contracts.Venues;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// Maç detayı: <c>{ id, type, state, startsAt, capacity, teamSize, missingPlayers, description, organizer: { displayName },
/// venue: { ...saha cevabı }, viewer: { relation, requestId, actions } }</c>. <c>startsAt</c> UTC'dir (<c>+00:00</c>); yerel saate istemci çevirir. <c>state</c>
/// saklanmaz, istek anında hesaplanır: Open, Full, Started, WithoutResult, Completed, Cancelled.
/// Dilim 22: <c>mvp: { winners: [{ displayName, isGuest }] }</c> maçın oyuncusu açıklandıysa (boş liste: oy yetmedi; adsız +1'de
/// <c>displayName</c> null), açıklanmadıysa <c>null</c>. Oy sayısı yok.
/// Dilim 34: <c>pricePerPlayer</c> kişi başı ücret (TL), yazılmadıysa <c>null</c>.
/// Dilim 35: <c>weekly: { repeats, nextOpened, heldSpots, askedMe }</c>; <c>heldSpots</c> cevabı beklenen eski kadro için tutulan yer
/// (<c>missingPlayers</c>'ın içinde), <c>askedMe</c> isteyene "bu hafta var mısın?" soruldu.
/// Karar 42: <c>tempo</c>; takım maçıysa <c>squad: { id, name, color, isAnnounced, isListed, isMember, canManage, myAnswer, coming, waiting }</c>,
/// son üçü yalnızca üyeye dolu.
/// </summary>
public sealed record MatchResponse(
    Guid Id,
    MatchType Type,
    MatchState State,
    DateTimeOffset StartsAt,
    int Capacity,
    int TeamSize,
    int MissingPlayers,
    string? Description,
    OrganizerResponse Organizer,
    VenueResponse Venue,
    ViewerResponse Viewer,
    MvpResponse? Mvp,
    int? PricePerPlayer,
    WeeklyResponse Weekly,
    Tempo? Tempo,
    Application.Queries.Squads.MatchSquadResult? Squad)
{
    public static MatchResponse From(MatchDetailResult match) => new(
        match.Id,
        match.Type,
        match.State,
        match.StartsAt,
        match.Capacity,
        MatchSizes.TeamSizeOf(match.Type, match.Capacity),
        match.MissingPlayers,
        match.Description,
        new OrganizerResponse(match.OrganizerDisplayName),
        VenueResponse.From(match.Venue),
        new ViewerResponse(match.Viewer.Relation, match.Viewer.RequestId, match.Viewer.Actions),
        match.Mvp is { } mvp ? new MvpResponse([.. mvp.Winners.Select(w => new MvpWinnerResponse(w.DisplayName, w.IsGuest))]) : null,
        match.PricePerPlayer,
        new WeeklyResponse(match.Weekly.Repeats, match.Weekly.NextOpened, match.Weekly.HeldSpots, match.Weekly.AskedMe),
        match.Tempo,
        match.Squad);
}

public sealed record WeeklyResponse(bool Repeats, bool NextOpened, int HeldSpots, bool AskedMe);

public sealed record MvpResponse(IReadOnlyList<MvpWinnerResponse> Winners);

public sealed record MvpWinnerResponse(string? DisplayName, bool IsGuest);

/// <summary>
/// İsteyenin bu maçla ilişkisi ve şu an basabileceği düğmeler (Dilim 13). Düğmeleri sunucu hesaplar: istemcide istek
/// kuralının kopyası yok, web ve mobil aynı listeyi çizer. <c>requestId</c> yalnızca bekleyen istek varken dolu: geri çekme,
/// kabul ve ret onunla yapılır. Başkasının durumu burada yok.
/// </summary>
public sealed record ViewerResponse(ViewerRelation Relation, Guid? RequestId, IReadOnlyList<ViewerAction> Actions);

/// <summary>
/// Organizatör yalnızca "Ahmet Y." (G1). Id, e-posta ve telefon yok: tanımadığın birinin maçına bakarken onun kim
/// olduğunu tam bilmen gerekmez. Nesne olarak duruyor ki ileride alan eklemek cevabı kırmasın.
/// </summary>
public sealed record OrganizerResponse(string DisplayName);
