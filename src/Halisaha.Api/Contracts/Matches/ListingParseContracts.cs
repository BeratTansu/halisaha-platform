using System.Globalization;
using Halisaha.Application.Queries.Listings;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

/// <summary><c>POST /api/matches/parse-listing</c> gövdesi (Dilim 19): <c>{ text }</c>, en fazla 500 karakter.</summary>
public sealed record ParseListingRequest(string? Text)
{
    public ParseListingQuery ToQuery(Guid actorId) => new(actorId, Text);

    public override string ToString() => "ParseListingRequest { Text = *** }";
}

/// <summary>
/// Formun önerisi: bulunamayan alan <c>null</c> ("SEÇ"), bulunan alan değer + ilandaki kanıt (karar 19-6). Tarih
/// <c>yyyy-MM-dd</c>, saat <c>HH:mm</c> (formun biçimi, İstanbul). Saha ilçesiyle gelir: form o ilçenin sahalarını yükleyip
/// seçer. <c>guests.missing</c> doluysa sayı "X kişi eksik"ten hesaplandı (karar 19-5). <c>description</c>: açıklamaya önerilen
/// metin, telefon ve e-postası çıkarılmış ilan. <c>unmatchedVenue</c>: ilandaki saha adı kayıtlı sahalarda bulunamadıysa o ad.
/// </summary>
public sealed record ListingParseResponse(
    ListingVenueResponse? Venue,
    ListingValueResponse<string>? Date,
    ListingValueResponse<string>? Time,
    ListingValueResponse<MatchType>? Type,
    ListingValueResponse<int>? TeamSize,
    ListingGuestsResponse? Guests,
    string Description,
    string? UnmatchedVenue)
{
    public static ListingParseResponse From(ListingParseResult result) => new(
        result.Venue is { } v ? new ListingVenueResponse(v.Id, v.Name, v.DistrictId, v.ProvinceId, v.Evidence) : null,
        result.Date is { } d ? new(d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.Evidence) : null,
        result.Time is { } t ? new(t.Value.ToString("HH:mm", CultureInfo.InvariantCulture), t.Evidence) : null,
        result.Type is { } type ? new(type.Value, type.Evidence) : null,
        result.TeamSize is { } size ? new(size.Value, size.Evidence) : null,
        result.Guests is { } g ? new ListingGuestsResponse(g.Count, g.Evidence, g.Missing) : null,
        result.Description,
        result.UnmatchedVenue);
}

public sealed record ListingValueResponse<T>(T Value, string Evidence);

public sealed record ListingVenueResponse(int Id, string Name, int DistrictId, int ProvinceId, string Evidence);

public sealed record ListingGuestsResponse(int Count, string Evidence, int? Missing);
