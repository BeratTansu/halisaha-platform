using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>
/// Maç açarken veritabanı gerektiren kontroller (Dilim 7). Tarih, kapasite ve açıklama kuralları domain'de (Match.Create).
/// </summary>
public static class MatchCreationErrors
{
    /// <summary>
    /// "Seni tanıyorum ama bu işi yapamazsın" (403): maçı yalnızca oyuncu profili olan açar (Karar 2). Kontrol
    /// olmasaydı veritabanının FK'si yakalardı ama kullanıcı anlamsız bir 500 görürdü (Karar 10).
    /// </summary>
    public static DomainException PlayerProfileRequired() =>
        DomainException.Forbidden("match.player_profile_required", "Only players can organize matches.");

    // 404 değil 400: saha URL'de değil, istek gövdesinde (venue.district_not_found ile aynı ilke).
    public static DomainException VenueNotFound() =>
        DomainException.Validation("match.venue_not_found", "The selected venue does not exist.");

    /// <summary>
    /// 409: istek geçerli, ama sahanın şu anki durumu maç açmayı engelliyor. Saha yeniden aktifleşirse aynı istek geçer.
    /// </summary>
    public static DomainException VenueInactive() =>
        DomainException.Conflict("match.venue_inactive", "The selected venue is not active.");
}
