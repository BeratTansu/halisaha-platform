using Halisaha.Web.Api;

namespace Halisaha.Web.Session;

/// <summary>
/// Zil rozetindeki okunmamış sayısı (Dilim 21). Sekme çubuğu sayfa değişince ve dakikada bir yeniler (21-7 A); Bildirimler
/// sayfası "okudum" dedikten sonra yeniler. Sunucuya ulaşılamazsa sayı olduğu gibi kalır: rozet hata göstermez.
/// </summary>
public sealed class NotificationBadge(NotificationClient notifications)
{
    public int Unread { get; private set; }

    /// <summary>Dilim 26 (V1 B): "Arkadaşlar" sekmesindeki rozet, bana gelen açık istek.</summary>
    public int FriendRequests { get; private set; }

    /// <summary>Dilim 32: okunmamış mesaj; zil sekmesinin sayısına eklenir.</summary>
    public int Messages { get; private set; }

    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (await notifications.UnreadCountAsync(cancellationToken) is { } counts
            && (counts.Count != Unread || counts.FriendRequests != FriendRequests || counts.Messages != Messages))
        {
            (Unread, FriendRequests, Messages) = (counts.Count, counts.FriendRequests, counts.Messages);
            Changed?.Invoke();
        }
    }
}
