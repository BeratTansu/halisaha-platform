using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Sunucunun <c>NotificationType</c>'ı (Dilim 21). Metin olarak gelir; Türkçe cümle <see cref="Matches.NotificationText"/>'te.</summary>
public enum NotificationType
{
    ApplicationReceived = 1,
    ApplicationAccepted = 2,
    ApplicationRejected = 3,
    InvitationReceived = 4,
    InvitationAccepted = 5,
    InvitationRejected = 6,
    RemovedFromRoster = 7,
    PlayerLeft = 8,
    MatchCancelled = 9,
    MvpAwarded = 10,
}

/// <summary>Bir bildirim: ne oldu, hangi maç, kim ("Ad S."), maç ne zaman ve nerede, okundu mu.</summary>
public sealed record Notification(
    Guid Id, NotificationType Type, Guid MatchId, string? ActorName, DateTimeOffset MatchStartsAt, string VenueName,
    DateTimeOffset CreatedAt, bool IsRead);

public sealed class NotificationClient(HttpClient http)
{
    /// <summary><c>GET /api/me/notifications</c>: son 30 gün, en yeni üstte, en fazla 50.</summary>
    public Task<ApiResult<List<Notification>>> ListAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<Notification>>(ct => http.GetAsync("api/me/notifications", ct), cancellationToken);

    /// <summary>Okunmamış sayısı; API'ye ulaşılamaz ya da reddederse null (rozet sessizce eskisini korur).</summary>
    public async Task<int?> UnreadCountAsync(CancellationToken cancellationToken = default)
    {
        var result = await ApiCall.ReadAsync<UnreadCount>(ct => http.GetAsync("api/me/notifications/unread-count", ct), cancellationToken);
        return result.Value?.Count;
    }

    /// <summary><c>POST /api/me/notifications/read</c>: <paramref name="upTo"/> ve öncesi okundu (21-5 A).</summary>
    public Task<ApiResult> MarkReadAsync(DateTimeOffset upTo, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync("api/me/notifications/read", new { upTo }, ApiJson.Options, ct), cancellationToken);

    private sealed record UnreadCount(int Count);
}
