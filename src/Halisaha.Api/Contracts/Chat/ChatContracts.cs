using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Queries.Chat;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Chat;

/// <summary><c>{ text }</c>: 1–500 karakter, yalnızca metin.</summary>
public sealed record SendMessageRequest(string? Text)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Length = {Text?.Length}");
        return true;
    }
}

public sealed record MessageSentResponse(Guid Id);

/// <summary><c>{ upTo }</c>: ekrandaki en yeni mesajın zamanı; boşsa şu an.</summary>
public sealed record MarkChatReadRequest(DateTimeOffset? UpTo);

/// <summary>
/// <c>{ title, matchStartsAt, jersey, canWrite, messages: [{ id, senderName, isMine, text, sentAt, jersey, isDeleted, seenBy, isDelivered }], hasOlder }</c>. Mesajlar
/// eskiden yeniye; <c>isDeleted</c> ise gönderen sildi ve <c>text</c> boş (Dilim 33).
/// <c>seenBy</c>: kendi mesajını kaç kişi gördü; başkasınınkinde ve "görüldü" ayarın kapalıysa <c>null</c>.
/// <c>isDelivered</c>: kendi mesajın en az bir alıcının cihazına ulaştı; başkasınınkinde <c>null</c>. Daha eskisi: <c>?before=</c> ilk mesajın <c>sentAt</c>'i. Gönderenin Id'si yok; engelle ve bildir mesajın Id'siyle.
/// </summary>
public sealed record ChatThreadResponse(
    string Title, DateTimeOffset? MatchStartsAt, JerseyResponse? Jersey, bool CanWrite, IReadOnlyList<ChatMessageResponse> Messages, bool HasOlder)
{
    public static ChatThreadResponse From(ChatThreadResult r) => new(
        r.Title, r.MatchStartsAt, JerseyResponse.From(r.Jersey), r.CanWrite,
        [.. r.Messages.Select(m => new ChatMessageResponse(m.Id, m.SenderName, m.IsMine, m.Text, m.SentAt, JerseyResponse.From(m.Jersey), m.IsDeleted, m.SeenBy, m.IsDelivered))],
        r.HasOlder);
}

public sealed record ChatMessageResponse(Guid Id, string SenderName, bool IsMine, string Text, DateTimeOffset SentAt, JerseyResponse? Jersey, bool IsDeleted, int? SeenBy, bool? IsDelivered);

/// <summary><c>GET /api/me/conversations</c> elemanı: <c>matchId</c> ya da <c>friendId</c> dolu.</summary>
public sealed record ConversationResponse(
    Guid? MatchId, Guid? FriendId, string Title, DateTimeOffset? MatchStartsAt, string LastText, string LastSenderName, bool LastIsMine,
    DateTimeOffset LastAt, int Unread, JerseyResponse? Jersey, bool LastIsDeleted)
{
    public static ConversationResponse From(ConversationRow r) => new(
        r.MatchId, r.FriendId, r.Title, r.MatchStartsAt, r.LastText, r.LastSenderName, r.LastIsMine, r.LastAt, r.Unread, JerseyResponse.From(r.Jersey),
        r.LastIsDeleted);
}

/// <summary><c>{ reason, note }</c>: mesajdan bildir. Mesajın metnini sunucu ekler.</summary>
public sealed record ReportMessageRequest(ReportReason Reason, string? Note);
