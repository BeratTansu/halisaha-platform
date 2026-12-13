using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Kodla gönderilen arkadaşlık isteği (Dilim 26, A1). Kabul edilince ya da gönderen geri çekince satır silinir; reddedilen ve
/// süresi dolan satır 30 günlük bekleme (B2) için durur, sonra temizlenir. Ret gönderene söylenmez: istek ona
/// "Sonuçlanmadı" olarak 7 gün görünür (<see cref="FriendshipPolicy.IsVisibleToSender"/>).
/// </summary>
public class FriendRequest : INotificationSource
{
    private readonly List<Notification> _notifications = [];

    public Guid Id { get; private set; }
    public Guid SenderId { get; private set; }
    public Guid RecipientId { get; private set; }
    public FriendRequestStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Reddedildiği an; açıkken <c>null</c>.</summary>
    public DateTimeOffset? RespondedAt { get; private set; }

    private FriendRequest() { } // EF Core

    internal FriendRequest(Guid senderId, Guid recipientId, DateTimeOffset now)
    {
        if (senderId == Guid.Empty || recipientId == Guid.Empty || senderId == recipientId)
        {
            throw new ArgumentException("A friend request needs two different players.");
        }

        Id = Guid.NewGuid();
        SenderId = senderId;
        RecipientId = recipientId;
        Status = FriendRequestStatus.Pending;
        CreatedAt = now;
        _notifications.Add(new Notification(recipientId, NotificationType.FriendRequestReceived, null, senderId, now));
    }

    /// <summary>Cevap bekliyor ve süresi dolmadı: kabul, ret ve geri çekme yalnızca bunda.</summary>
    public bool IsOpenAt(DateTimeOffset now) =>
        Status == FriendRequestStatus.Pending && now < CreatedAt + FriendshipPolicy.RequestLifetime;

    /// <summary>
    /// Sonuçlandığı an: ret anı ya da süresinin dolduğu an (hesaplanır, saklanmaz). Açık istekte <c>null</c>.
    /// </summary>
    public DateTimeOffset? ClosedAt(DateTimeOffset now) => Status switch
    {
        FriendRequestStatus.Rejected => RespondedAt,
        _ when !IsOpenAt(now) => CreatedAt + FriendshipPolicy.RequestLifetime,
        _ => null,
    };

    internal void Reject(DateTimeOffset now)
    {
        Status = FriendRequestStatus.Rejected;
        RespondedAt = now;
    }

    public IReadOnlyList<Notification> TakeNotifications()
    {
        var taken = _notifications.ToList();
        _notifications.Clear();
        return taken;
    }
}
