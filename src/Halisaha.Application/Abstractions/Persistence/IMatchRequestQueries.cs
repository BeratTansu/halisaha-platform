using Halisaha.Application.Queries.Requests;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>İstek okuma sorguları (Dilim 8). Entity yüklemez, doğrudan projeksiyon yapar.</summary>
public interface IMatchRequestQueries
{
    /// <summary>
    /// Maçın organizatörü; maç yoksa <c>null</c>. Başvuru listesinin "kim görebilir" kontrolü için: kilit gerekmez, çünkü
    /// organizatör değişmez.
    /// </summary>
    Task<Guid?> GetOrganizerIdAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Bekleyen başvurular (davetler değil: onlara oyuncu cevap verir), ilk gelen üstte. Oyuncu "Ad S." (G1), pozisyon ve
    /// seviye ile; tam soyadı veritabanından çıkmaz. Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyList<PendingApplicationResult>> ListPendingApplicationsAsync(Guid matchId, CancellationToken cancellationToken);
}
