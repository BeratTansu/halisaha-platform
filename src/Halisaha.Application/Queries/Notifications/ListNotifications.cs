using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Notifications;

/// <summary>
/// Bir bildirim, okuyanın gözünden: ne oldu (<see cref="Type"/>), hangi maçta, kim yaptı ("Ad S."), maç ne zaman ve nerede.
/// Metni istemci üretir (21-2 A2).
/// </summary>
/// <remarks>
/// Dilim 26: arkadaşlık olaylarında maç yok; <see cref="MatchId"/>, <see cref="MatchStartsAt"/> ve <see cref="VenueName"/> boş.
/// <see cref="ActorId"/> istemcinin arkadaşın profiline gitmesi için (yalnızca arkadaşlık olaylarında dolu).
/// </remarks>
public sealed record NotificationResult(
    Guid Id,
    NotificationType Type,
    Guid? MatchId,
    string? ActorName,
    DateTimeOffset? MatchStartsAt,
    string? VenueName,
    DateTimeOffset CreatedAt,
    bool IsRead,
    Guid? ActorId = null,
    Guid? SquadId = null,
    string? SquadName = null);

/// <summary>Saklama ve liste sınırları (21-6 A). Temizlik ile liste aynı sayıyı kullanır: temizlik gecikse de liste aynı görünür.</summary>
public static class NotificationLimits
{
    public const int RetentionDays = 30;

    public const int MaxListed = 50;

    /// <summary>Bundan eskisi listede görünmez, sayılmaz ve temizlikte silinir.</summary>
    public static DateTimeOffset OldestKept(DateTimeOffset now) => now.AddDays(-RetentionDays);
}

public sealed record ListNotificationsQuery(Guid ActorId);

/// <summary><c>GET /api/me/notifications</c>: son 30 günün bildirimleri, en yeni üstte, en fazla 50. Hiçbir şey yazmaz.</summary>
public sealed class ListNotificationsHandler(INotificationStore notifications, TimeProvider timeProvider)
{
    public Task<IReadOnlyList<NotificationResult>> HandleAsync(ListNotificationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var since = NotificationLimits.OldestKept(timeProvider.GetUtcNow());
        return notifications.ListAsync(query.ActorId, since, NotificationLimits.MaxListed, cancellationToken);
    }
}

public sealed record CountUnreadNotificationsQuery(Guid ActorId);

/// <summary><c>GET /api/me/notifications/unread-count</c>: zil rozetindeki sayı. İstemci sayfa değişince ve dakikada bir sorar (21-7 A).</summary>
public sealed class CountUnreadNotificationsHandler(INotificationStore notifications, TimeProvider timeProvider)
{
    public Task<int> HandleAsync(CountUnreadNotificationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        return notifications.CountUnreadAsync(query.ActorId, NotificationLimits.OldestKept(timeProvider.GetUtcNow()), cancellationToken);
    }
}
