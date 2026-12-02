using Halisaha.Application.Queries.Venues;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Saha okuma sorguları (Dilim 6). Entity yüklemez, doğrudan DTO'ya projeksiyon yapar (Karar 6).</summary>
public interface IVenueQueries
{
    /// <summary>
    /// Yalnızca aktif sahalar, ada göre sıralı; <paramref name="districtId"/> verilirse yalnızca o ilçedekiler.
    /// Pasif saha listede görünmez: yeni maç için seçilememeli. Sayfalama yok (saha sayısı az, YAGNI).
    /// </summary>
    Task<IReadOnlyList<VenueResult>> ListActiveAsync(int? districtId, CancellationToken cancellationToken);

    /// <summary>Tek saha, pasif olsa da (eski bir maçın ekranı sahasını açabilmeli). Yoksa <c>null</c>.</summary>
    Task<VenueResult?> GetAsync(int venueId, CancellationToken cancellationToken);
}
