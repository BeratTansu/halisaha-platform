using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Arama kartı: <c>POST /api/matches/search</c> cevabının bir elemanı.</summary>
public sealed record MatchSummary(
    Guid Id,
    MatchType Type,
    DateTimeOffset StartsAt,
    int Capacity,
    int MissingPlayers,
    MatchVenueSummary Venue,
    double? DistanceKm,
    ViewerRelation? MyStatus);

public sealed record MatchVenueSummary(int Id, string Name, string District);

public sealed record MatchSearchPage(IReadOnlyList<MatchSummary> Items, int Page, int PageSize, bool HasMore);

/// <summary>
/// Nerede aranacağı: konum ya da ilçe ya da hiçbiri (sunucu profil ilçesine bakar). Konum yalnızca istek gövdesinde
/// gider, adrese yazılmaz (Karar 12: URL'ler loglara ve tarayıcı geçmişine düşer).
/// </summary>
public sealed record SearchArea(double? Latitude = null, double? Longitude = null, int? DistrictId = null)
{
    public static SearchArea ProfileDistrict { get; } = new();

    public static SearchArea Near(double latitude, double longitude) => new(latitude, longitude);

    public static SearchArea District(int districtId) => new(DistrictId: districtId);
}

/// <summary>Maç çağrıları (Dilim 13). Hepsi <see cref="ApiCall"/> kalıbıyla: değer, kodlu red ya da ulaşılamadı.</summary>
public sealed class MatchClient(HttpClient http)
{
    /// <summary>
    /// Yalnızca verilen alanlar gönderilir; boş gövde "profil ilçem" demektir. Yarıçap gönderilmez: sunucunun
    /// varsayılanı (10 km) kullanılır.
    /// </summary>
    public Task<ApiResult<MatchSearchPage>> SearchAsync(SearchArea area, int page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(area);
        var body = new Dictionary<string, object> { ["page"] = page };
        if (area is { Latitude: { } latitude, Longitude: { } longitude })
        {
            body["latitude"] = latitude;
            body["longitude"] = longitude;
        }
        else if (area.DistrictId is { } districtId)
        {
            body["districtId"] = districtId;
        }

        return ApiCall.ReadAsync<MatchSearchPage>(ct => http.PostAsJsonAsync("api/matches/search", body, ApiJson.Options, ct), cancellationToken);
    }
}
