using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Notifications;

namespace Halisaha.Application.Commands.Notifications;

/// <summary>
/// Saklama süresi (21-6 A): 30 günden eski bildirimler, okunmuş ya da değil, silinir. Liste ve sayı aynı sınırı kullandığı
/// için temizlik geciksa de kullanıcı farkı görmez; temizlik yalnızca veriyi gerçekten yok eder (KVKK: gerektiği kadar sakla).
/// </summary>
public sealed class CleanUpNotificationsHandler(INotificationStore notifications, TimeProvider timeProvider)
{
    /// <returns>Silinen satır sayısı.</returns>
    public Task<int> HandleAsync(CancellationToken cancellationToken) =>
        notifications.DeleteOlderThanAsync(NotificationLimits.OldestKept(timeProvider.GetUtcNow()), cancellationToken);
}
