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
    /// Maçın bekleyen istekleri, ilk gelen üstte: başvurular ve (Dilim 10'dan beri) organizatörün gönderdiği davetler,
    /// <c>Type</c> ile ayrılır. Oyuncu "Ad S." (G1), pozisyon ve seviye ile; tam soyadı veritabanından çıkmaz. Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyList<PendingApplicationResult>> ListPendingApplicationsAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Oyuncuya gelen bekleyen davetler (Dilim 10), henüz başlamamış maçlarınki, en erken maç üstte. Maç iptal edildiyse
    /// de döner (davet "kapandı" görünür, Karar 9); başlamış maçın daveti düşer. Organizatör "Ad S.". Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyList<MyInvitationRow>> ListMyInvitationsAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken);
}
