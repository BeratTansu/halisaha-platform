using Halisaha.Api.Contracts.Notifications;
using Halisaha.Application.Abstractions.Phones;
using Halisaha.Application.Commands.Phones;
using Halisaha.Application.Queries.Chat;

namespace Halisaha.Api.Contracts.Phones;

public sealed record RegisterPhoneRequest(string? RefreshToken, string? Address, string? Key)
{
    public PhoneRegistration ToCommand() => new(RefreshToken ?? "", Address ?? "", Key ?? "");

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("RefreshToken = ***, Address = ***, Key = ***");
        return true;
    }
}

public sealed record PhoneKeyRequest(string? Key)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Key = ***");
        return true;
    }
}

/// <param name="Since">Önceki okumanın <c>now</c>'u; boşsa ya da 24 saatten eskiyse son 24 saat.</param>
public sealed record ReadPhoneAlertsRequest(string? Key, DateTimeOffset? Since)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Key = ***, Since = {Since}");
        return true;
    }
}

/// <summary>Okunmamış mesajı olan sohbet: <c>matchId</c> (kadro) ya da <c>friendId</c> (birebir) dolu.</summary>
public sealed record PhoneChatResponse(Guid? MatchId, Guid? FriendId, string Title, string Sender, string Text, int Unread, DateTimeOffset At)
{
    public static PhoneChatResponse From(ConversationRow row) => new(row.MatchId, row.FriendId, row.Title, row.LastSenderName, row.LastText, row.Unread, row.LastAt);

    // Mesaj metni kişisel veri: ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"MatchId = {MatchId}, FriendId = {FriendId}, Unread = {Unread}, At = {At}");
        return true;
    }
}

public sealed record PhoneAlertsResponse(DateTimeOffset Now, IReadOnlyList<NotificationResponse> Notifications, IReadOnlyList<PhoneChatResponse> Chats)
{
    public static PhoneAlertsResponse From(PhoneAlertsResult result) => new(
        result.Now, [.. result.Notifications.Select(NotificationResponse.From)], [.. result.Chats.Select(PhoneChatResponse.From)]);
}
