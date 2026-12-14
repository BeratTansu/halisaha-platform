using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Bildirimler (Dilim 26, A8): yazma, kurallar için sayılar, admin listesi ve saklama temizliği.</summary>
public interface IReportStore
{
    /// <summary>
    /// B6: bildiren bildirileni tanıyor mu: arkadaşlar, bildiren onu engellemiş, bildirilen bildirene arkadaşlık isteği atmış
    /// (herhangi bir durumda), ya da
    /// ikisi <paramref name="sharedMatchSince"/>'den beri başlayan bir maçın kadrosundaydı. Takip etmez.
    /// </summary>
    Task<bool> AreAcquaintedAsync(Guid reporterId, Guid reportedId, DateTimeOffset sharedMatchSince, CancellationToken cancellationToken);

    Task<bool> HasOpenReportAsync(Guid reporterId, Guid reportedId, CancellationToken cancellationToken);

    Task<int> CountSinceAsync(Guid reporterId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Admin listesi: en yeni üstte; <paramref name="openOnly"/> incelenmemişler.</summary>
    Task<IReadOnlyList<Queries.Friends.AdminReportResult>> ListAsync(bool openOnly, int take, CancellationToken cancellationToken);

    /// <summary>İncelemek için (takip edilir).</summary>
    Task<Report?> GetAsync(Guid reportId, CancellationToken cancellationToken);

    /// <summary>Parti 2: kişi hakkındaki incelenmemiş bildirimler (takip edilir); askıyla birlikte incelendi olurlar.</summary>
    Task<IReadOnlyList<Report>> GetOpenAboutAsync(Guid reportedId, CancellationToken cancellationToken);

    void Add(Report report);

    /// <summary>
    /// Saklama: <paramref name="cutoff"/>'tan eski bildirimleri siler; silinen sayı. Bir askı kaydının dayanağı olan bildirim, kayıt
    /// yaşadıkça kalır (Parti 2).
    /// </summary>
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
