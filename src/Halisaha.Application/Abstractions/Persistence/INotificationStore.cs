using Halisaha.Application.Queries.Notifications;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Bildirimleri okuma, okundu sayma ve temizleme (Dilim 21). Yazmak burada değil: bildirim, onu doğuran değişiklikle aynı
/// SaveChanges'ta yazılır. Her yöntem tek SQL komutu ve hepsi alıcıyla sınırlı (temizlik hariç): başkasının satırı ne
/// okunur ne değişir.
/// </summary>
public interface INotificationStore
{
    /// <summary>
    /// Alıcının <paramref name="since"/>'den yeni bildirimleri, en yeni üstte, en fazla <paramref name="limit"/>. Aktör "Ad S."
    /// (silinmişse anonim ad), maçın saati ve sahası projeksiyonla gelir.
    /// </summary>
    Task<IReadOnlyList<NotificationResult>> ListAsync(Guid recipientUserId, DateTimeOffset since, int limit, CancellationToken cancellationToken);

    /// <summary>Alıcının <paramref name="since"/>'den yeni, okunmamış bildirim sayısı.</summary>
    Task<int> CountUnreadAsync(Guid recipientUserId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>
    /// Alıcının <paramref name="upTo"/> ve öncesindeki okunmamış bildirimlerine <paramref name="readAt"/> yazar; kaç satır
    /// değiştiğini döner. Tekrar çağrılabilir: okunmuşa dokunmaz.
    /// </summary>
    Task<int> MarkReadAsync(Guid recipientUserId, DateTimeOffset upTo, DateTimeOffset readAt, CancellationToken cancellationToken);

    /// <summary><paramref name="cutoff"/>'tan eski bütün bildirimleri siler (okunmuş ya da değil); kaç satır silindiğini döner.</summary>
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
