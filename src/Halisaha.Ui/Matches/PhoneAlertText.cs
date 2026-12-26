using Halisaha.Web.Api;
using Halisaha.Web.Device;
using Halisaha.Web.Session;

namespace Halisaha.Web.Matches;

/// <summary>Zilin ve sohbetin telefondaki bildirimi. Cümleler zildekilerle aynı (<see cref="NotificationText"/>).</summary>
public static class PhoneAlertText
{
    /// <summary>Sinyal geldi ama sunucu okunamadı: kişi bir şey olduğunu bilsin.</summary>
    public static PhoneAlert Unread(DateTimeOffset now) => new("unread", PhoneAlertChannel.Matches, Brand.Name, "Yeni bir bildirimin var", "/notifications", now);

    public static PhoneAlert Of(Notification notification, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var when = notification.MatchStartsAt is { } startsAt ? MatchText.When(startsAt, clock) : null;
        var text = string.Join(" · ", new[] { when, notification.VenueName }.Where(p => !string.IsNullOrEmpty(p)));
        return new PhoneAlert(
            notification.Id.ToString(), Channel(notification.Type), NotificationText.Sentence(notification), text, NotificationText.Href(notification),
            notification.CreatedAt);
    }

    public static PhoneAlert Of(PhoneChat chat)
    {
        ArgumentNullException.ThrowIfNull(chat);
        var more = chat.Unread > 1 ? $" ({chat.Unread})" : "";
        return chat.FriendId is { } friend
            ? new PhoneAlert($"chat-{friend}", PhoneAlertChannel.Messages, chat.Title + more, chat.Text, $"/friends/{friend}/messages", chat.At)
            : new PhoneAlert(
                $"chat-{chat.MatchId}", PhoneAlertChannel.RosterChat, $"Kadro: {chat.Title}{more}", $"{chat.Sender}: {chat.Text}", $"/matches/{chat.MatchId}/chat",
                chat.At);
    }

    public static PhoneAlertChannel Channel(NotificationType type) => type switch
    {
        NotificationType.FriendRequestReceived or NotificationType.FriendRequestAccepted or NotificationType.FriendLinkJoined => PhoneAlertChannel.Friends,
        // Takımın maçı da maç: kadro ve "var mısın?" takım kanalını kapatanı da ilgilendirir.
        NotificationType.SquadMatchCall or NotificationType.SquadRosterChosen or NotificationType.SquadRosterNotChosen
            or NotificationType.SquadRosterReminder or NotificationType.MatchHandedOver => PhoneAlertChannel.Matches,
        >= NotificationType.SquadInvitationReceived => PhoneAlertChannel.Teams,
        _ => PhoneAlertChannel.Matches,
    };
}
