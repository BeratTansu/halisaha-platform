using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Commands.Availability;

/// <summary>
/// Süresi dolan müsaitlikleri siler (Dilim 27; bildirim temizliğiyle aynı turda). Okuyan her sorgu süreyi zaten kendisi
/// denetler: temizlik gecikse de kimse havuzda fazladan görünmez, bu iş yalnızca veriyi gerçekten yok eder (KVKK: en çok 4 hafta).
/// </summary>
public sealed class CleanUpAvailabilityHandler(IAvailabilityRepository availability, TimeProvider timeProvider)
{
    /// <returns>Silinen satır sayısı.</returns>
    public Task<int> HandleAsync(CancellationToken cancellationToken) =>
        availability.DeleteExpiredAsync(timeProvider.GetUtcNow(), cancellationToken);
}
