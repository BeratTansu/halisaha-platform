using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;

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
    /// Maçın bekleyen istekleri, ilk gelen üstte: başvurular ve (Dilim 10'dan beri) organizatörün gönderdiği davetler,
    /// <c>Type</c> ile ayrılır. Oyuncu "Ad S." (G1), pozisyon ve seviye ile; tam soyadı veritabanından çıkmaz. Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyList<PendingApplicationResult>> ListPendingApplicationsAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Oyuncunun bekleyen istekleri (Dilim 10), türüne göre: <c>Invitation</c> = bana gelen davetler, <c>Application</c> =
    /// gönderdiğim başvurular. Yalnızca henüz başlamamış maçlarınki, en erken maç üstte. Maç iptal edildiyse de döner
    /// (istek "kapandı" görünür, Karar 9); başlamış maçınki düşer. Organizatör "Ad S.". Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyList<MyRequestRow>> ListMyPendingAsync(Guid playerId, RequestType type, DateTimeOffset now, CancellationToken cancellationToken);
}
