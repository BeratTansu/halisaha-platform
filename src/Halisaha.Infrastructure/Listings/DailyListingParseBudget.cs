using Halisaha.Application.Abstractions.Listings;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Listings;

/// <summary>
/// Günlük tavan (karar 19-3), bellekte: gün UTC'ye göre döner. Uygulama yeniden başlarsa sayaç sıfırlanır; tek sunuculu
/// kurulumda kabul edilen sınır (en kötü durumda sağlayıcının kendi kotası 429 verir, o da 503 olur). Birden çok sunucuya
/// geçilirse sayaç veritabanına taşınır. Singleton: sayaç bütün isteklerde ortak.
/// </summary>
internal sealed class DailyListingParseBudget(IOptions<ListingParsingOptions> options, TimeProvider timeProvider) : IListingParseBudget
{
    private readonly Lock _gate = new();
    private DateOnly _day;
    private int _used;

    public bool TryConsume()
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        lock (_gate)
        {
            if (today != _day)
            {
                (_day, _used) = (today, 0);
            }

            if (_used >= options.Value.DailyLimit)
            {
                return false;
            }

            _used++;
            return true;
        }
    }
}
