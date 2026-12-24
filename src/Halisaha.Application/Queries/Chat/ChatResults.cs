using Halisaha.Application.Queries.Me;

namespace Halisaha.Application.Queries.Chat;

public sealed record MatchChatFacts(DateTimeOffset StartsAt, string VenueName, bool OnRoster);

public sealed record ChatFriend(string DisplayName, JerseySummary? Jersey);

/// <summary>
/// Gönderenin Id'si istemciye verilmez (kadro gibi): engelle ve bildir mesajın Id'siyle. <paramref name="IsDeleted"/> (Dilim 33): gönderen
/// sildi, metin boş.
/// </summary>
public sealed record ChatMessageRow(Guid Id, string SenderName, bool IsMine, string Text, DateTimeOffset SentAt, bool IsDeleted)
{
    public JerseySummary? Jersey { get; init; }

    /// <summary>
    /// Dilim 33: mesajımı kaç kişi gördü (birebirde 0 ya da 1). Yalnızca kendi mesajımda; başkasınınkinde, silinende ve benim ayarım
    /// kapalıysa <c>null</c>. Ayarını kapatanlar sayılmaz.
    /// </summary>
    public int? SeenBy { get; init; }

    /// <summary>
    /// Dilim 33: mesajım en az bir alıcının cihazına ulaştı. Yalnızca kendi mesajımda; başkasınınkinde ve silinende <c>null</c>. "Görüldü"
    /// ayarından bağımsız.
    /// </summary>
    public bool? IsDelivered { get; init; }

    // Metin kişisel veri: ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Id = {Id}, IsMine = {IsMine}, SentAt = {SentAt}");
        return true;
    }
}

/// <summary>Bir sohbet: maçınki (<see cref="MatchId"/>) ya da arkadaşla (<see cref="FriendId"/>).</summary>
public sealed record ConversationRow(
    Guid? MatchId, Guid? FriendId, string Title, DateTimeOffset? MatchStartsAt, string LastText, string LastSenderName, bool LastIsMine,
    DateTimeOffset LastAt, int Unread)
{
    /// <summary>Son mesaj silindi (Dilim 33); <c>LastText</c> boş.</summary>
    public bool LastIsDeleted { get; init; }

    public JerseySummary? Jersey { get; init; }

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"MatchId = {MatchId}, FriendId = {FriendId}, LastAt = {LastAt}, Unread = {Unread}");
        return true;
    }
}

/// <summary>Bir yazarın mesajının ulaştığı sohbet; <paramref name="MatchId"/> boşsa aramızdaki.</summary>
public sealed record DeliveredThread(Guid? MatchId, Guid AuthorId);

/// <summary>Mesajın yazıldığı yer: maç ya da arkadaş, tam biri.</summary>
public sealed record MessagePlace(Guid? MatchId, Guid? RecipientId);

public sealed record VisibleMessage(Guid SenderId, string Text, bool IsDeleted)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"SenderId = {SenderId}");
        return true;
    }
}

/// <param name="Title">Maçta saha adı, arkadaşta "Ad S.".</param>
/// <param name="Messages">Eskiden yeniye.</param>
public sealed record ChatThreadResult(
    string Title, DateTimeOffset? MatchStartsAt, JerseySummary? Jersey, bool CanWrite, IReadOnlyList<ChatMessageRow> Messages, bool HasOlder);
