using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// One thing a user is told about one of his matches (Dilim 21). An event, not a state: "Ahmet accepted your application"
/// stays true even after Mert leaves the match, so it is stored, not computed (21-1 A: state is computed, events are stored).
/// Holds only ids (21-2 A2): the text is made by the client, the names come from the users table, so a deleted actor
/// shows as the anonymous name with nothing left to clean up here.
/// Born only inside <see cref="Match"/>, in the same change as the event; never edited except for <see cref="ReadAt"/>.
/// </summary>
public class Notification
{
    public Guid Id { get; private set; }

    /// <summary>The user who sees it (AspNetUsers.Id).</summary>
    public Guid RecipientUserId { get; private set; }

    public NotificationType Type { get; private set; }

    public Guid MatchId { get; private set; }

    /// <summary>
    /// Who caused it (organizer or player). Never the recipient. Dilim 22: <c>null</c> for an event nobody caused, the MVP
    /// result (the votes decided it, and who voted for whom is never told).
    /// </summary>
    public Guid? ActorUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the recipient opened the list with it on screen (21-5 A); null = unread.</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    private Notification() { } // EF Core

    internal Notification(Guid recipientUserId, NotificationType type, Guid matchId, Guid? actorUserId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown notification type.");
        }

        if (recipientUserId == Guid.Empty || actorUserId == Guid.Empty || matchId == Guid.Empty)
        {
            throw new ArgumentException("Recipient, actor and match are required.");
        }

        if ((actorUserId is null) != (type == NotificationType.MvpAwarded))
        {
            // Yalnızca MVP sonucunun aktörü yok; diğer her olayı biri yaptı.
            throw new ArgumentException($"A {type} notification {(actorUserId is null ? "needs" : "has no")} actor.", nameof(actorUserId));
        }

        if (recipientUserId == actorUserId)
        {
            // Nobody is told about what he did himself; Match.Notify filters this, so reaching here is a bug.
            throw new InvalidOperationException("A notification cannot be sent to its own actor.");
        }

        Id = Guid.NewGuid();
        RecipientUserId = recipientUserId;
        Type = type;
        MatchId = matchId;
        ActorUserId = actorUserId;
        CreatedAt = now;
    }
}
