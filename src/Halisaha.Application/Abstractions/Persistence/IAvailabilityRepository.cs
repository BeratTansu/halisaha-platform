using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// "Müsaitim" satırları (Dilim 27). Kişi başına bir satır. Okuyup yazan komutlar önce sahibinin profilini kilitler
/// (<see cref="IPlayerProfileRepository.LockAsync"/>, Dilim 28): iki sekme ve hesap silme aynı sırada bekler.
/// </summary>
public interface IAvailabilityRepository
{
    /// <summary>Takip edilen satır (süresi dolmuş olsa da; temizlik işi henüz silmemiş olabilir) ya da <c>null</c>.</summary>
    Task<PlayerAvailability?> GetAsync(Guid userId, CancellationToken cancellationToken);

    void Add(PlayerAvailability availability);

    /// <summary>"Müsait değilim": satırı hemen siler (tek komut). Satır yoksa 0.</summary>
    Task<int> DeleteAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Süresi <paramref name="now"/>'dan önce dolmuş bütün satırlar (gece işi). Geçmiş tutulmaz.</summary>
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
