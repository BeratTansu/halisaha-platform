using Halisaha.Application.Queries.Me;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// "Maçlarım" sorguları (Dilim 10, Karar 3A). Çizgi maçın başlama saati: başlamamış ve iptal edilmemiş maç yaklaşan,
/// gerisi geçmiş. Entity yüklemez, doğrudan projeksiyon; her biri tek SQL komutu.
/// </summary>
public interface IMyMatchQueries
{
    /// <summary>Kadrosunda olduğum (organizatör dahil), açık ve henüz başlamamış maçlar; en erken üstte.</summary>
    Task<IReadOnlyList<MyMatchRow>> ListUpcomingAsync(Guid playerId, DateTimeOffset now, int skip, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Kadrosunda olduğum, başlamış ya da kapanmış (tamamlanan, iptal edilen) maçlar, kendi yoklamamla (G3: yalnızca
    /// benimki); artı cevap vermeden maçı başlayan davetlerim (iptal edilen maçınki hariç). En yeni maç üstte.
    /// </summary>
    Task<IReadOnlyList<MyMatchRow>> ListPastAsync(Guid playerId, DateTimeOffset now, int skip, int take, CancellationToken cancellationToken);
}
