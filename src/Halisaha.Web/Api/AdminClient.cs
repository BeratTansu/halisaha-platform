using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Askıya alınırsa ne olur (V1 A alt sayfası).</summary>
public sealed record SuspensionPreview(Guid UserId, string FullName, int OpenReports, int MatchesToCancel, int MatchesToLeave);

/// <summary>Askıyla olanlar.</summary>
public sealed record SuspensionDone(int CancelledMatches, int LeftMatches, int ReviewedReports);

/// <summary>"Askıdakiler"de bir kişi.</summary>
public sealed record ActiveSuspension(Guid UserId, string FullName, DateTimeOffset SuspendedAt, string? SuspendedByName, string Note, int ReportCount);

/// <summary>Askıya alma uçları (Dilim 26 Parti 2). Yalnızca admin; başkasına API 403 der.</summary>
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
}
