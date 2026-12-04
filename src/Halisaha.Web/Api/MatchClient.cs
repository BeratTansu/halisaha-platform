using System.Net.Http.Json;
using Halisaha.Web.Forms;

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

/// <summary><c>GET /api/matches/{id}</c>: maçın kendisi herkese aynı, <see cref="Viewer"/> isteyene özel.</summary>
public sealed record MatchDetail(
    Guid Id,
    MatchType Type,
    MatchState State,
    DateTimeOffset StartsAt,
    int Capacity,
    int MissingPlayers,
    string? Description,
    MatchOrganizer Organizer,
    MatchVenue Venue,
    MatchViewer Viewer);

public sealed record MatchOrganizer(string DisplayName);

public sealed record MatchVenue(int Id, string Name, string Address, LocationOption District, LocationOption Province);

/// <summary>İsteyenin ilişkisi ve basabileceği düğmeler; <see cref="RequestId"/> yalnızca bekleyen istek varken.</summary>
public sealed record MatchViewer(ViewerRelation Relation, Guid? RequestId, IReadOnlyList<ViewerAction> Actions);

/// <summary><c>GET /api/matches/{id}/roster</c>: herkes "Ad S."; <see cref="RosterPlayer.IsMe"/> yalnızca benim satırım.</summary>
public sealed record MatchRoster(IReadOnlyList<RosterPlayer> Players, int ExternalPlayerCount);

public sealed record RosterPlayer(string DisplayName, Position Position, bool IsOrganizer, bool IsMe);

/// <summary>Maç aç formundaki saha: <c>GET /api/venues?districtId=</c> elemanının kullanılan kısmı (yalnızca aktifler gelir).</summary>
public sealed record VenueOption(int Id, string Name, string Address);

public sealed record MatchCreated(Guid Id);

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

    public Task<ApiResult<MatchDetail>> GetAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchDetail>(ct => http.GetAsync($"api/matches/{matchId}", ct), cancellationToken);

    public Task<ApiResult<MatchRoster>> GetRosterAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchRoster>(ct => http.GetAsync($"api/matches/{matchId}/roster", ct), cancellationToken);

    /// <summary>
    /// Detaydaki bir düğmenin isteği. Hangi düğmenin çıkacağını sunucu söyler (viewer.actions); burada yalnızca her
    /// düğmenin hangi adrese gittiği var, kural yok.
    /// </summary>
    public Task<ApiResult> PerformAsync(Guid matchId, ViewerAction action, Guid? requestId, CancellationToken cancellationToken = default)
    {
        var url = action switch
        {
            ViewerAction.Apply => $"api/matches/{matchId}/applications",
            ViewerAction.Leave => $"api/matches/{matchId}/leave",
            ViewerAction.Withdraw => $"api/matches/{matchId}/requests/{Required(requestId)}/withdraw",
            ViewerAction.AcceptInvitation => $"api/matches/{matchId}/requests/{Required(requestId)}/accept",
            ViewerAction.DeclineInvitation => $"api/matches/{matchId}/requests/{Required(requestId)}/reject",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action."),
        };

        return ApiCall.SendAsync(ct => http.PostAsync(url, content: null, ct), cancellationToken);
    }

    /// <summary>Bir ilçenin aktif sahaları, ada göre (karar 4A).</summary>
    public Task<ApiResult<List<VenueOption>>> VenuesAsync(int districtId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<VenueOption>>(ct => http.GetAsync($"api/venues?districtId={districtId}", ct), cancellationToken);

    /// <summary><c>POST /api/matches</c>: 201 + yeni maçın Id'si.</summary>
    public Task<ApiResult<MatchCreated>> CreateAsync(object request, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchCreated>(ct => http.PostAsJsonAsync("api/matches", request, ApiJson.Options, ct), cancellationToken);

    private static Guid Required(Guid? requestId) =>
        requestId ?? throw new ArgumentException("This action needs the pending request's id.", nameof(requestId));
}
