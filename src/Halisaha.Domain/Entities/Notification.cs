using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// One thing a user is told about (Dilim 21). An event, not a state: "Ahmet accepted your application"
/// stays true even after Mert leaves the match, so it is stored, not computed (21-1 A: state is computed, events are stored).
/// Holds only ids (21-2 A2): the text is made by the client, the names come from the users table, so a deleted actor
/// shows as the anonymous name with nothing left to clean up here.
/// Born only inside a <see cref="INotificationSource"/> (a <see cref="Match"/>, or since Dilim 26 a friend request or a
/// friendship, Dilim 36 a venue suggestion), in the same change as the event; never edited except for <see cref="ReadAt"/>.
/// </summary>
public class Notification
{
    public Guid Id { get; private set; }

    /// <summary>The user who sees it (AspNetUsers.Id).</summary>
    public Guid RecipientUserId { get; private set; }

    public NotificationType Type { get; private set; }

    /// <summary>The match it is about; <c>null</c> exactly for the events that belong to no match: friendship (Dilim 26), venue suggestion (Dilim 36).</summary>
    public Guid? MatchId { get; private set; }

    /// <summary>Karar 42: the team, exactly for the events that belong to a team and no match.</summary>
    public Guid? SquadId { get; private set; }

    /// <summary>
    /// Who caused it (organizer or player). Never the recipient. Dilim 22: <c>null</c> for an event nobody caused, the MVP
    /// result (the votes decided it, and who voted for whom is never told); Dilim 35: the reminder and the weekly match opened by the clock.
    /// </summary>
    public Guid? ActorUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the recipient opened the list with it on screen (21-5 A); null = unread.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    private Notification() { } // EF Core

    internal Notification(Guid recipientUserId, NotificationType type, Guid? matchId, Guid? actorUserId, DateTimeOffset now, Guid? squadId = null)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown notification type.");
        }

        if (recipientUserId == Guid.Empty || actorUserId == Guid.Empty || matchId == Guid.Empty)
        {
            throw new ArgumentException("Recipient, actor and match are required.");
        }

        if ((matchId is null) != (IsAboutFriendship(type) || IsAboutSquad(type) || type == NotificationType.VenueSuggestionApproved))
        {
            // Dilim 26: arkadaşlık olayları maça bağlı değil; diğer her olay bir maçta oldu.
            throw new ArgumentException($"A {type} notification {(matchId is null ? "needs" : "has no")} match.", nameof(matchId));
        }

        if ((squadId is not null) != IsAboutSquad(type))
        {
            throw new ArgumentException($"A {type} notification {(squadId is null ? "needs" : "has no")} team.", nameof(squadId));
        }

        if ((actorUserId is null) != HasNoActor(type))
        {
            // MVP sonucu ve (Dilim 35) saatin gelmesiyle doğanların aktörü yok; diğer her olayı biri yaptı.
            throw new ArgumentException($"A {type} notification {(actorUserId is null ? "needs" : "has no")} actor.", nameof(actorUserId));
        }

        if (recipientUserId == actorUserId)
        {
            // Nobody is told about what he did himself; the sources filter this, so reaching here is a bug.
            throw new InvalidOperationException("A notification cannot be sent to its own actor.");
        }

        Id = Guid.NewGuid();
        RecipientUserId = recipientUserId;
        Type = type;
        MatchId = matchId;
        SquadId = squadId;
        ActorUserId = actorUserId;
        CreatedAt = now;
    }

    private static bool HasNoActor(NotificationType type) =>
        type is NotificationType.MvpAwarded or NotificationType.WeeklyOpened or NotificationType.WeeklyStopped or NotificationType.MatchReminder
            or NotificationType.VenueSuggestionApproved or NotificationType.SquadCaptaincyReceived or NotificationType.SquadClosedByAdmin
            or NotificationType.SquadNameReset or NotificationType.SquadRosterReminder or NotificationType.MatchHandedOver
            or NotificationType.SquadOfferClosed or NotificationType.OpponentLost or NotificationType.VenueBookingReminder
            or NotificationType.ScoreAgreed or NotificationType.SquadApplicationRejected;

    /// <summary>Karar 42: takım olayı mı (takımı var, maçı yok). Takım maçının olayları maça bağlıdır.</summary>
    public static bool IsAboutSquad(NotificationType type) => type is
        (>= NotificationType.SquadInvitationReceived and <= NotificationType.SquadNameReset)
        or (>= NotificationType.SquadOfferReceived and <= NotificationType.SquadOfferClosed)
        or (>= NotificationType.SquadApplicationReceived and <= NotificationType.SquadApplicationRejected);

    /// <summary>Dilim 26: arkadaşlık olayı mı (maça bağlı olmayan).</summary>
    public static bool IsAboutFriendship(NotificationType type) =>
        type is NotificationType.FriendRequestReceived or NotificationType.FriendRequestAccepted or NotificationType.FriendLinkJoined;
}

/// <summary>
/// Bildirim doğuran şey (Dilim 26'da Match'ten genelleştirildi). Kayıt anında <c>HalisahaDbContext</c> değişen her kaynağın
/// bildirimlerini alır ve aynı SaveChanges'ta yazar: olay ve bildirimi ya birlikte yazılır ya hiç.
/// </summary>
public interface INotificationSource
{
    /// <summary>Bu değişiklikte doğan bildirimleri verir ve listeyi boşaltır: ikinci çağrı boş döner.</summary>
    IReadOnlyList<Notification> TakeNotifications();
}
