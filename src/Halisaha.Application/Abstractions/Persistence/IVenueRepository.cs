using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Sahayı yazmak için (Dilim 6). Karar 10'daki "Venue için repository yok, ihtiyaç doğunca eklenir" koşulu
/// güncellemeyle doğdu: sahayı yükleyip domain metodunu (SetDetails, Deactivate) çağırmak gerekiyor ve Application
/// EF Core'u bilmiyor. Kaydetmez: SaveChanges ve commit <see cref="IUnitOfWork"/>'ün işidir. Okuma ekranları
/// bunu değil <see cref="IVenueQueries"/>'i kullanır.
/// </summary>
public interface IVenueRepository
{
    void Add(Venue venue);

    /// <summary>
    /// Sahayı değişiklikleri izlenecek şekilde yükler (pasif olsa da). Yoksa <c>null</c>. Bir UnitOfWork
    /// transaction'ı içinde çağrılır: UnitOfWork başlarken change tracker'ın boş olmasını ister.
    /// </summary>
    Task<Venue?> GetAsync(int venueId, CancellationToken cancellationToken);
}
