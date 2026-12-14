using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Askı kayıtları (Dilim 26 Parti 2): admin ekranının soruları ve yazma. Kişinin anlık durumu profilde; bu depo geçmişi tutar.
/// </summary>
public interface ISuspensionStore
{
    /// <summary>
    /// Askıya alınacak kişi: tam adı ("Ad Soyad", admin görür), silinmiş mi, askıda mı ve hakkındaki açık bildirim sayısı. Oyuncu
    /// profili yoksa (admin ya da böyle biri yok) <c>null</c>. Takip etmez, kilitlemez.
    /// </summary>
    Task<SuspensionSubject?> GetSubjectAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Askı mailinin alıcısı: hesabın e-postası ve adı; kullanıcı yoksa <c>null</c>.</summary>
    Task<Email.SuspensionContact?> GetContactAsync(Guid userId, CancellationToken cancellationToken);

    void Add(Suspension suspension);

    /// <summary>Kişinin açık (kaldırılmamış) askı kaydı, takip edilir; yoksa <c>null</c>.</summary>
    Task<Suspension?> GetActiveAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>"Askıdakiler" (admin): açık kayıtlar, en yeni üstte, en çok <paramref name="take"/>.</summary>
    Task<IReadOnlyList<Queries.Admin.ActiveSuspensionResult>> ListActiveAsync(int take, CancellationToken cancellationToken);

    /// <summary>
    /// Saklama (KVKK): <paramref name="liftedBefore"/>'dan önce kaldırılmış kayıtları siler; silinen sayı. Dayanak bildirimleri bir
    /// sonraki bildirim temizliğinde (180 günü geçtiyse) gider.
    /// </summary>
    Task<int> DeleteLiftedBeforeAsync(DateTimeOffset liftedBefore, CancellationToken cancellationToken);
}

public sealed record SuspensionSubject(Guid UserId, string FullName, bool IsDeleted, bool IsSuspended, int OpenReports);
