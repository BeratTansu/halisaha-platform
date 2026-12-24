using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>
/// Saha hatalarından veritabanı gerektirenler. Ad, adres ve koordinat kuralları domain'de (Venue).
/// </summary>
public static class VenueErrors
{
    /// <summary>URL'deki saha yok (404).</summary>
    public static DomainException NotFound() =>
        DomainException.NotFound("venue.not_found", "The venue does not exist.");

    // 404 değil 400: ilçe URL'de değil, istek gövdesinde. ProfileErrors.DistrictNotFound ile aynı ilke.
    public static DomainException DistrictNotFound() =>
        DomainException.Validation("venue.district_not_found", "The selected district does not exist.");

    /// <summary>Koordinat geçerli ama Türkiye'nin dışında: çoğu zaman enlem ve boylam yer değiştirmiştir (400).</summary>
    public static DomainException OutsideTurkey() =>
        DomainException.Validation("venue.outside_turkey", "The coordinates are outside Turkey.");
}
