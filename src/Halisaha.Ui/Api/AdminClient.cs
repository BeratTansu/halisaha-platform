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

public sealed record AdminAttention(int OpenReports, DateTimeOffset? OldestOpenReportAt, int MatchesAtClosedVenues, int PendingSuggestions = 0);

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
    int TotalMatches,
    string? Phone = null,
    VenueFeatures? Features = null);

public sealed record AdminVenueList(IReadOnlyList<AdminVenue> Items, int Page, int PageSize, int Total, int ActiveCount, int ClosedCount);

public sealed record VenueCreated(int Id);

internal sealed record OpenReportCount(int Count);

/// <summary>Yönetici tablosunda bir üye (Dilim 36b). Telefon ve e-posta sunucudan gelmez.</summary>
public sealed record AdminMember(
    Guid UserId, string FullName, string DistrictName, string ProvinceName, Forms.Position Position, DateTimeOffset JoinedAt, DateTimeOffset? SuspendedAt,
    int OpenReports, int PlayedMatches, int OrganizedMatches);

public sealed record AdminMemberList(IReadOnlyList<AdminMember> Items, int Page, int PageSize, int Total, int ActiveCount, int SuspendedCount);

public sealed record AdminMemberReport(Guid Id, ReportReason Reason, DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt);

public sealed record AdminMemberSuspension(
    DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, DateTimeOffset? LiftedAt, string? LiftedByName);

public sealed record AdminMemberDetail(
    AdminMember Member, int UpcomingMatches, int AbsentMatches, IReadOnlyList<AdminMemberReport> Reports,
    IReadOnlyList<AdminMemberSuspension> Suspensions);

/// <summary>Yönetici tablosunda bir maç (Dilim 36b), salt okunur.</summary>
public sealed record AdminMatch(
    Guid Id, DateTimeOffset StartsAt, MatchType Type, MatchState State, int Capacity, int Filled, int VenueId, string VenueName, bool VenueIsActive,
    string DistrictName, Guid OrganizerId, string OrganizerName, bool RepeatsWeekly);

public sealed record AdminMatchList(
    IReadOnlyList<AdminMatch> Items, int Page, int PageSize, int Total, int UpcomingCount, int PastCount, int CancelledCount);

public sealed record AdminMatchPlayer(Guid UserId, string FullName, bool IsOrganizer, bool IsDeleted, Attendance Attendance);

public sealed record AdminMatchDetail(
    AdminMatch Match, string? Description, int? PricePerPlayer, DateTimeOffset CreatedAt, DateTimeOffset? CancelledAt, DateTimeOffset? CompletedAt,
    int? ScoreA, int? ScoreB, int PendingRequests, IReadOnlyList<AdminMatchPlayer> Players, IReadOnlyList<string?> Guests);

public enum AdminActionType
{
    VenueCreated = 1,
    VenueUpdated = 2,
    VenueClosed = 3,
    VenueReopened = 4,
    MemberSuspended = 5,
    SuspensionLifted = 6,
    ReportReviewed = 7,
    SuggestionApproved = 8,
    SuggestionDeclined = 9,
    SquadNameReset = 10,
    SquadClosed = 11,
    SquadReportDismissed = 12,
}

/// <summary>İşlem kaydının satırı (Dilim 36b).</summary>
public sealed record AdminAction(
    Guid Id, DateTimeOffset CreatedAt, AdminActionType Type, string AdminName, int? VenueId, string? VenueName, Guid? UserId, string? UserName,
    string? Detail);

public sealed record AdminActionList(IReadOnlyList<AdminAction> Items, int Page, int PageSize, int Total);

/// <summary>Oyuncunun saha önerisi, yöneticinin gördüğü (Dilim 36c).</summary>
public sealed record AdminVenueSuggestion(
    Guid Id, string Name, LocationOption District, LocationOption Province, string? Note, VenueSuggestionStatus Status, DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt, int? VenueId, Guid? SuggestedById, string? SuggestedByName);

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

    public Task<ApiResult<AdminMemberList>> MembersAsync(string query, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminMemberList>(ct => http.GetAsync("api/admin/members" + query, ct), cancellationToken);

    public Task<ApiResult<AdminMemberDetail>> MemberAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminMemberDetail>(ct => http.GetAsync($"api/admin/members/{userId}", ct), cancellationToken);

    public Task<ApiResult<AdminMatchList>> MatchesAsync(string query, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminMatchList>(ct => http.GetAsync("api/admin/matches" + query, ct), cancellationToken);

    public Task<ApiResult<AdminMatchDetail>> MatchAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminMatchDetail>(ct => http.GetAsync($"api/admin/matches/{matchId}", ct), cancellationToken);

    public Task<ApiResult<AdminActionList>> ActionsAsync(string query, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminActionList>(ct => http.GetAsync("api/admin/actions" + query, ct), cancellationToken);

    public Task<ApiResult<List<AdminVenueSuggestion>>> SuggestionsAsync(bool pendingOnly, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<AdminVenueSuggestion>>(
            ct => http.GetAsync("api/admin/venue-suggestions" + (pendingOnly ? "?status=pending" : ""), ct), cancellationToken);

    public Task<ApiResult<AdminVenueSuggestion>> SuggestionAsync(Guid suggestionId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AdminVenueSuggestion>(ct => http.GetAsync($"api/admin/venue-suggestions/{suggestionId}", ct), cancellationToken);

    public Task<ApiResult> DeclineSuggestionAsync(Guid suggestionId, VenueSuggestionStatus reason, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            ct => http.PostAsJsonAsync($"api/admin/venue-suggestions/{suggestionId}/decline", new { reason }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<VenueCreated>> CreateVenueAsync(object body, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<VenueCreated>(ct => http.PostAsJsonAsync("api/venues", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> UpdateVenueAsync(int venueId, object body, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/venues/{venueId}", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> SetVenueActiveAsync(int venueId, bool active, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/venues/{venueId}/{(active ? "activate" : "deactivate")}", null, ct), cancellationToken);
}
