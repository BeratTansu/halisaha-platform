using Halisaha.Web.Api;

namespace Halisaha.Web.Session;

/// <summary>
/// Zil rozetindeki okunmamış sayısı (Dilim 21). Sekme çubuğu sayfa değişince ve dakikada bir yeniler (21-7 A); Bildirimler
/// sayfası "okudum" dedikten sonra yeniler. Sunucuya ulaşılamazsa sayı olduğu gibi kalır: rozet hata göstermez.
/// </summary>
public sealed class NotificationBadge(NotificationClient notifications)
{
    public int Unread { get; private set; }

    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (await notifications.UnreadCountAsync(cancellationToken) is { } count && count != Unread)
        {
            Unread = count;
            Changed?.Invoke();
        }
    }
}
