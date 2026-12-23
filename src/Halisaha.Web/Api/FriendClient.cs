using System.Net.Http.Json;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Api;

/// <summary>Arkadaş listesinde bir kişi (Dilim 26): "Ad S.", birinci pozisyon, ne zamandan beri.</summary>
public sealed record Friend(Guid UserId, string DisplayName, Position Position, DateTimeOffset Since, Jersey? Jersey = null);

public sealed record IncomingFriendRequest(Guid Id, Guid SenderId, string SenderName, Position SenderPosition, DateTimeOffset SentAt);

/// <summary><c>Pending</c> cevap bekliyor (geri çekilebilir); <c>Unresolved</c> "Sonuçlanmadı" (B2: ret söylenmez).</summary>
public enum OutgoingRequestState { Pending = 1, Unresolved = 2 }

public sealed record OutgoingFriendRequest(
    Guid Id, Guid RecipientId, string RecipientName, Position RecipientPosition, DateTimeOffset SentAt, OutgoingRequestState State);

public sealed record FriendRequests(IReadOnlyList<IncomingFriendRequest> Incoming, IReadOnlyList<OutgoingFriendRequest> Outgoing);

public sealed record FriendRequestSent(Guid? RequestId, Guid PlayerId, string DisplayName, bool BecameFriends);

/// <summary>Kadro kartından istek (Parti 2): kişinin Id'si dönmez.</summary>
public sealed record RosterFriendRequestSent(string DisplayName, bool BecameFriends);

/// <summary>Arkadaşın profili (A6). <c>Hidden</c> ise yalnızca ad ve tarih; <c>Level</c> boş = "Henüz belli değil".</summary>
public sealed record FriendProfile(
    Guid UserId, string DisplayName, DateTimeOffset Since, bool Hidden, Position? Position, Position? SecondaryPosition,
    PlayingSide? Side, int? Matches, int? Mvps, int? Level, Jersey? Jersey = null, int? Goals = null, int? Assists = null);

/// <summary>Davet bağlantım: belirteç (adres <c>/f/{token}</c>), ne zamana kadar, kaç kişi katıldı.</summary>
public sealed record FriendLink(string Token, DateTimeOffset ExpiresAt, int JoinedCount);

/// <summary>Etkin bağlantım ya da yok.</summary>
public sealed record MyFriendLink(FriendLink? Link);

public sealed record FriendLinkPreview(string OwnerName, DateTimeOffset ExpiresAt);

public sealed record FriendLinkAccepted(Guid FriendId, string DisplayName, bool AlreadyFriends);

public sealed record BlockedPlayer(Guid UserId, string DisplayName, DateTimeOffset BlockedAt);

/// <summary>Bildirme sebebi (A8); Türkçe adı <see cref="Matches.FriendText.Reason"/>.</summary>
public enum ReportReason { Harassment = 1, FakeAccount = 2, NoShow = 3, Other = 4 }

/// <summary>
/// Admin listesinde bir bildirim (B7). Parti 2: bildirilen hakkındaki açık bildirim sayısı ve şu an askıda mı (kartta "Askıya al" ya da
/// "Askıda").
/// </summary>
public sealed record AdminReport(
    Guid Id, string? ReporterName, Guid ReportedId, string ReportedName, ReportReason Reason, string? Note,
    DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt, int ReportedOpenReports = 0, bool ReportedSuspended = false, string? MessageText = null);

/// <summary>Arkadaşlar, istekler, davet bağlantısı, engel ve bildir uçları (Dilim 26).</summary>
public sealed class FriendClient(HttpClient http)
{
    public Task<ApiResult<List<Friend>>> FriendsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<Friend>>(ct => http.GetAsync("api/me/friends", ct), cancellationToken);

    public Task<ApiResult<FriendProfile>> ProfileAsync(Guid friendId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<FriendProfile>(ct => http.GetAsync($"api/me/friends/{friendId}", ct), cancellationToken);

    public Task<ApiResult> RemoveAsync(Guid friendId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/me/friends/{friendId}", ct), cancellationToken);

    public Task<ApiResult<FriendRequests>> RequestsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<FriendRequests>(ct => http.GetAsync("api/me/friend-requests", ct), cancellationToken);

    public Task<ApiResult<FriendRequestSent>> SendRequestAsync(string code, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<FriendRequestSent>(ct => http.PostAsJsonAsync("api/me/friend-requests", new { code }, ApiJson.Options, ct), cancellationToken);

    /// <summary><paramref name="action"/>: <c>accept</c>, <c>reject</c> ya da <c>withdraw</c>.</summary>
    public Task<ApiResult> AnswerAsync(Guid requestId, string action, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/me/friend-requests/{requestId}/{action}", null, ct), cancellationToken);

    /// <summary>Etkin bağlantım; yoksa (204) <c>Link</c> boş.</summary>
    public async Task<ApiResult<MyFriendLink>> MyLinkAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("api/me/friend-link", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                return ApiResult<MyFriendLink>.Ok(new MyFriendLink(null));
            }

            if (!response.IsSuccessStatusCode)
            {
                return ApiResult<MyFriendLink>.Failed(await ApiError.ReadAsync(response, cancellationToken));
            }

            return ApiResult<MyFriendLink>.Ok(new MyFriendLink(
                await response.Content.ReadFromJsonAsync<FriendLink>(ApiJson.Options, cancellationToken)));
        }
        catch (HttpRequestException)
        {
            return ApiResult<MyFriendLink>.NoConnection;
        }
    }

    public Task<ApiResult<FriendLink>> CreateLinkAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<FriendLink>(ct => http.PostAsync("api/me/friend-link", null, ct), cancellationToken);

    public Task<ApiResult> RevokeLinkAsync(CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync("api/me/friend-link", ct), cancellationToken);

    public Task<ApiResult<FriendLinkPreview>> PreviewLinkAsync(string token, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<FriendLinkPreview>(ct => http.GetAsync($"api/friend-links/{Uri.EscapeDataString(token)}", ct), cancellationToken);

    public Task<ApiResult<FriendLinkAccepted>> AcceptLinkAsync(string token, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<FriendLinkAccepted>(ct => http.PostAsync($"api/friend-links/{Uri.EscapeDataString(token)}/accept", null, ct), cancellationToken);

    public Task<ApiResult<List<BlockedPlayer>>> BlocksAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<BlockedPlayer>>(ct => http.GetAsync("api/me/blocks", ct), cancellationToken);

    public Task<ApiResult> BlockAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync("api/me/blocks", new { userId }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> UnblockAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/me/blocks/{userId}", ct), cancellationToken);

    public Task<ApiResult> ReportAsync(Guid userId, ReportReason reason, string? note, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync("api/reports", new { userId, reason, note }, ApiJson.Options, ct), cancellationToken);

    /// <summary>Kadro kartı (Dilim 26 Parti 2): kişi Id'siyle değil, bu maçtaki katılımıyla.</summary>
    public Task<ApiResult<RosterFriendRequestSent>> RequestFromRosterAsync(Guid matchId, Guid participationId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<RosterFriendRequestSent>(ct => http.PostAsync($"api/matches/{matchId}/participants/{participationId}/friend-request", null, ct), cancellationToken);

    public Task<ApiResult> BlockFromRosterAsync(Guid matchId, Guid participationId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/matches/{matchId}/participants/{participationId}/block", null, ct), cancellationToken);

    public Task<ApiResult> ReportFromRosterAsync(Guid matchId, Guid participationId, ReportReason reason, string? note, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync($"api/matches/{matchId}/participants/{participationId}/report", new { reason, note }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<List<AdminReport>>> AdminReportsAsync(bool openOnly, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<AdminReport>>(ct => http.GetAsync(openOnly ? "api/admin/reports?status=open" : "api/admin/reports", ct), cancellationToken);

    public Task<ApiResult> ReviewReportAsync(Guid reportId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/admin/reports/{reportId}/review", null, ct), cancellationToken);
}
