using System.Text;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// <c>POST /api/matches/search</c> gövdesi. Hepsi isteğe bağlı: konum (<c>latitude</c> + <c>longitude</c>, isteğe
/// bağlı <c>radiusKm</c>) ya da <c>districtId</c>; hiçbiri yoksa profil ilçesi. Konum URL'de değil gövdede taşınır:
/// URL'ler erişim loglarına, tarayıcı geçmişine ve proxy'lere yazılır, gövde yazılmaz.
/// </summary>
public sealed record SearchMatchesRequest(
    double? Latitude = null,
    double? Longitude = null,
    double? RadiusKm = null,
    int? DistrictId = null,
    int? Page = null,
    int? PageSize = null)
{
    public SearchMatchesQuery ToQuery(Guid actorId) =>
        new(actorId, Latitude, Longitude, RadiusKm, DistrictId, Page, PageSize);

    // Konum kişisel veri: ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Latitude = ***, Longitude = ***, RadiusKm = {RadiusKm}, DistrictId = {DistrictId}, ");
        builder.Append($"Page = {Page}, PageSize = {PageSize}");
        return true;
    }
}

/// <summary>
/// Arama cevabı: <c>{ items, page, pageSize, hasMore }</c>. Toplam sayı yok: <c>hasMore</c> "bir sonraki sayfa var mı"
/// sorusunu ek bir COUNT sorgusu olmadan cevaplar.
/// </summary>
public sealed record MatchSearchResponse(IReadOnlyList<MatchSummaryResponse> Items, int Page, int PageSize, bool HasMore)
{
    public static MatchSearchResponse From(MatchSearchResult result) => new(
        [.. result.Items.Select(MatchSummaryResponse.From)], result.Page, result.PageSize, result.HasMore);
}

/// <summary>
/// Listedeki bir maç: detaydan ince. Durum yok (listede yalnızca katılınabilir maçlar var), organizatör yok (detayda).
/// <c>distanceKm</c> yalnızca konumla aramada dolu, 0,1 km'ye yuvarlı. <c>myStatus</c> (Dilim 13, karar 2B): arayanın bu
/// maçla ilişkisi (Organizer, Participant, Invited, Applicant) ya da <c>null</c>; kartta rozet olur. <c>pricePerPlayer</c> (Dilim 34): TL, yazılmadıysa <c>null</c>.
/// </summary>
public sealed record MatchSummaryResponse(
    Guid Id,
    MatchType Type,
    DateTimeOffset StartsAt,
    int Capacity,
    int TeamSize,
    int MissingPlayers,
    MatchVenueSummaryResponse Venue,
    double? DistanceKm,
    ViewerRelation? MyStatus,
    FriendsInMatchResponse? Friends,
    int? PricePerPlayer)
{
    public static MatchSummaryResponse From(MatchSummaryResult match) => new(
        match.Id,
        match.Type,
        match.StartsAt,
        match.Capacity,
        MatchSizes.TeamSizeOf(match.Type, match.Capacity),
        match.MissingPlayers,
        new MatchVenueSummaryResponse(match.VenueId, match.VenueName, match.DistrictName),
        match.DistanceKm,
        match.MyStatus,
        match.Friends is { } friends ? new FriendsInMatchResponse(friends.FirstName, friends.Count) : null,
        match.PricePerPlayer);
}

public sealed record MatchVenueSummaryResponse(int Id, string Name, string District);

/// <summary>Dilim 26 (V5 A): <c>{ firstName, count }</c>; "Mert K." ve kadrodaki arkadaş sayısı ("Mert ve 2 arkadaşın bu maçta").</summary>
public sealed record FriendsInMatchResponse(string FirstName, int Count);
