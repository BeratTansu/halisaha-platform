using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// İki oyuncunun karşılıklı arkadaşlığı (Dilim 26). Yönsüz: tek satır, <see cref="UserAId"/> her zaman küçük Id (veritabanında
/// CHECK ve birincil anahtar), böylece Ahmet–Mert ile Mert–Ahmet iki ayrı satır olamaz. Arkadaşlıktan çıkınca satır silinir.
/// </summary>
public class Friendship : INotificationSource
{
    private readonly List<Notification> _notifications = [];

    public Guid UserAId { get; private set; }
    public Guid UserBId { get; private set; }
    public FriendshipSource Source { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private Friendship() { } // EF Core

    /// <param name="told">Bildirimi alan: isteği gönderen ya da bağlantının sahibi.</param>
    /// <param name="actor">Arkadaşlığı kuran hamleyi yapan: isteği kabul eden ya da bağlantıyla katılan.</param>
    internal Friendship(Guid told, Guid actor, FriendshipSource source, NotificationType type, DateTimeOffset now)
    {
        if (told == Guid.Empty || actor == Guid.Empty || told == actor)
        {
            throw new ArgumentException("A friendship needs two different players.");
        }

        (UserAId, UserBId) = Order(told, actor);
        Source = source;
        CreatedAt = now;
        _notifications.Add(new Notification(told, type, null, actor, now));
    }

    /// <summary>
    /// Çiftin saklanan sırası: küçük Id önce. <see cref="Guid.CompareTo(Guid)"/> alanları sayı olarak karşılaştırır; bu, metin
    /// biçiminin sırası ve PostgreSQL'in uuid sırasıyla aynıdır (CHECK kısıtı veritabanında: sıra ikisinde de aynı olmalı).
    /// </summary>
    public static (Guid A, Guid B) Order(Guid first, Guid second) =>
        first.CompareTo(second) < 0 ? (first, second) : (second, first);

    public bool Involves(Guid userId) => UserAId == userId || UserBId == userId;

    public Guid OtherOf(Guid userId) =>
        UserAId == userId ? UserBId
        : UserBId == userId ? UserAId
        : throw new ArgumentException("The user is not in this friendship.", nameof(userId));

    public IReadOnlyList<Notification> TakeNotifications()
    {
        var taken = _notifications.ToList();
        _notifications.Clear();
        return taken;
    }

}
