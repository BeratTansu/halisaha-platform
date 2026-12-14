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

    void Add(Suspension suspension);
}

public sealed record SuspensionSubject(Guid UserId, string FullName, bool IsDeleted, bool IsSuspended, int OpenReports);
