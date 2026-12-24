using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Askıya alınırsa ne olur (V1 A alt sayfası).</summary>
public sealed record SuspensionPreview(Guid UserId, string FullName, int OpenReports, int MatchesToCancel, int MatchesToLeave);

/// <summary>Askıyla olanlar.</summary>
public sealed record SuspensionDone(int CancelledMatches, int LeftMatches, int ReviewedReports);

/// <summary>"Askıdakiler"de bir kişi.</summary>
public sealed record ActiveSuspension(Guid UserId, string FullName, DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, int ReportCount);

/// <summary>Özet (Dilim 36a): yalnızca sayılar ve sahalar.</summary>
public sealed record AdminOverview(
    AdminAttention Attention,
    AdminMembers Members,
    AdminMatches Matches,
    AdminVenueTotals Venues,
    IReadOnlyList<AdminWeek> Weeks,
    IReadOnlyList<AdminBusyVenue> BusyVenues,
    IReadOnlyList<AdminDistrictWithoutVenue> DistrictsWithoutVenue);

public sealed record AdminAttention(int OpenReports, DateTimeOffset? OldestOpenReportAt, int MatchesAtClosedVenues);

public sealed record AdminMembers(int Active, int NewLast7Days, int Suspended);

public sealed record AdminMatches(int Upcoming, int OpenSpots);

public sealed record AdminVenueTotals(int Active, int Closed);

public sealed record AdminWeek(DateOnly StartsOn, int Matches, int NewMembers);

public sealed record AdminBusyVenue(int VenueId, string Name, string DistrictName, int Matches);

public sealed record AdminDistrictWithoutVenue(int DistrictId, string DistrictName, int ProvinceId, string ProvinceName, int Members);

/// <summary>Yönetici tablosunda bir saha.</summary>
public sealed record AdminVenue(
    int Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    bool IsActive,
    LocationOption District,
    LocationOption Province,
    int UpcomingMatches,
    int WeeklySeries,
    int TotalMatches);

public sealed record AdminVenueList(IReadOnlyList<AdminVenue> Items, int Page, int PageSize, int Total, int ActiveCount, int ClosedCount);

public sealed record VenueCreated(int Id);

internal sealed record OpenReportCount(int Count);

/// <summary>Yönetici uçları (Dilim 26 Parti 2, 36a). Yalnızca admin; başkasına API 403 der.</summary>
public sealed class AdminClient(HttpClient http)
{
    public Task<ApiResult<SuspensionPreview>> PreviewAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SuspensionPreview>(ct => http.GetAsync($"api/admin/users/{userId}/suspension-preview", ct), cancellationToken);

    public Task<ApiResult<SuspensionDone>> SuspendAsync(Guid userId, string note, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SuspensionDone>(ct => http.PostAsJsonAsync($"api/admin/users/{userId}/suspension", new { note }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> LiftAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/admin/users/{userId}/suspension", ct), cancellationToken);

    public Task<ApiResult<List<ActiveSuspension>>> SuspensionsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<ActiveSuspension>>(ct => http.GetAsync("api/admin/suspensions", ct), cancellationToken);

    public Task<ApiResult<AdminOverview>> OverviewAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminOverview>(ct => http.GetAsync("api/admin/overview", ct), cancellationToken);

    /// <summary>Menüdeki sayı; okunamazsa <c>null</c> (sayı hata göstermez).</summary>
    public async Task<int?> OpenReportCountAsync(CancellationToken cancellationToken = default) =>
        (await ApiCall.ReadAsync<OpenReportCount>(ct => http.GetAsync("api/admin/reports/open-count", ct), cancellationToken)).Value?.Count;

    /// <param name="query">Hazır sorgu ("?search=arena&amp;page=2"); boş olabilir.</param>
    /// <param name="cancellationToken">İptal.</param>
    public Task<ApiResult<AdminVenueList>> VenuesAsync(string query, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminVenueList>(ct => http.GetAsync("api/admin/venues" + query, ct), cancellationToken);

    public Task<ApiResult<AdminVenue>> VenueAsync(int venueId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminVenue>(ct => http.GetAsync($"api/admin/venues/{venueId}", ct), cancellationToken);

    public Task<ApiResult<VenueCreated>> CreateVenueAsync(object body, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<VenueCreated>(ct => http.PostAsJsonAsync("api/venues", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> UpdateVenueAsync(int venueId, object body, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/venues/{venueId}", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> SetVenueActiveAsync(int venueId, bool active, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/venues/{venueId}/{(active ? "activate" : "deactivate")}", null, ct), cancellationToken);
}
