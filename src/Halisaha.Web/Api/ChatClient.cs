using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>
/// Bir mesaj (Dilim 32). Gönderenin Id'si gelmez; engelle ve bildir <see cref="Id"/> ile. Dilim 33: silinmişse metin boş;
/// <see cref="SeenBy"/> yalnızca kendi mesajımda ve "görüldü" ayarım açıksa dolu;
/// <see cref="IsDelivered"/> kendi mesajımda her zaman.
/// </summary>
public sealed record ChatMessage(
    Guid Id, string SenderName, bool IsMine, string Text, DateTimeOffset SentAt, Jersey? Jersey = null, bool IsDeleted = false, int? SeenBy = null,
    bool? IsDelivered = null);

/// <summary>Bir sohbet; mesajlar eskiden yeniye. <see cref="Title"/> maçta saha adı, arkadaşta "Ad S.".</summary>
public sealed record ChatThreadPage(
    string Title, DateTimeOffset? MatchStartsAt, Jersey? Jersey, bool CanWrite, IReadOnlyList<ChatMessage> Messages, bool HasOlder);

public sealed record Conversation(
    Guid? MatchId, Guid? FriendId, string Title, DateTimeOffset? MatchStartsAt, string LastText, string LastSenderName, bool LastIsMine,
    DateTimeOffset LastAt, int Unread, Jersey? Jersey = null, bool LastIsDeleted = false);

/// <summary>Sohbet uçları (Dilim 32). <paramref name="http"/> adresi: maçınki ya da arkadaşınki, <see cref="OfMatch"/> / <see cref="OfFriend"/>.</summary>
public sealed class ChatClient(HttpClient http)
{
    public static string OfMatch(Guid matchId) => $"api/matches/{matchId}/messages";

    public static string OfFriend(Guid friendId) => $"api/me/friends/{friendId}/messages";

    public Task<ApiResult<List<Conversation>>> ConversationsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<Conversation>>(ct => http.GetAsync("api/me/conversations", ct), cancellationToken);

    public Task<ApiResult<ChatThreadPage>> ReadAsync(string thread, DateTimeOffset? before = null, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<ChatThreadPage>(
            ct => http.GetAsync(before is { } b ? $"{thread}?before={Uri.EscapeDataString(b.ToUniversalTime().ToString("O"))}" : thread, ct), cancellationToken);

    public Task<ApiResult> SendAsync(string thread, string text, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync(thread, new { text }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> MarkReadAsync(string thread, DateTimeOffset upTo, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync($"{thread}/read", new { upTo }, ApiJson.Options, ct), cancellationToken);

    /// <summary>Uygulamam şu ana kadarki mesajları aldı: yazanlarda iki gri tik.</summary>
    public Task<ApiResult> MarkDeliveredAsync(CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync("api/me/messages/delivered", null, ct), cancellationToken);

    public Task<ApiResult> DeleteAsync(Guid messageId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/messages/{messageId}", ct), cancellationToken);

    public Task<ApiResult> ReportAsync(Guid messageId, ReportReason reason, string? note, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync($"api/messages/{messageId}/report", new { reason, note }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> BlockSenderAsync(Guid messageId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/messages/{messageId}/block", null, ct), cancellationToken);
}
