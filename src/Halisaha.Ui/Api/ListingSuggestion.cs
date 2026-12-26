namespace Halisaha.Web.Api;

/// <summary>
/// <c>POST /api/matches/parse-listing</c> cevabı (Dilim 19): her alan ya <c>null</c> (ilanda bulunamadı, organizatör seçer) ya da
/// değer + ilandan kanıt. Tarih <c>yyyy-MM-dd</c>, saat <c>HH:mm</c>. Saha ilçesiyle gelir. <see cref="Description"/>: açıklamaya
/// önerilen metin, telefon ve e-postası sunucuda çıkarılmış.
/// </summary>
public sealed record ListingSuggestion(
    ListingVenue? Venue,
    ListingValue<string>? Date,
    ListingValue<string>? Time,
    ListingValue<MatchType>? Type,
    ListingValue<int>? TeamSize,
    ListingGuests? Guests,
    string? Description = null,
    string? UnmatchedVenue = null);

public sealed record ListingValue<T>(T Value, string Evidence);

public sealed record ListingVenue(int Id, string Name, int DistrictId, int ProvinceId, string Evidence);

/// <summary><see cref="Missing"/> doluysa sayı "X kişi eksik"ten hesaplandı (karar 19-5).</summary>
public sealed record ListingGuests(int Count, string Evidence, int? Missing);
