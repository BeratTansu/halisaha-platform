using Halisaha.Application.Queries.GetMe;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Queries.Venues;

/// <summary>
/// Sahanın okuma modeli: liste ve detay aynı alanları döner. Entity değil, sorgunun doğrudan ürettiği DTO
/// (Karar 6). İl ve ilçe adları aynı sorguda gelir; istemci ayrıca sormaz.
/// </summary>
public sealed record VenueResult(
    int Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    bool IsActive,
    LocationSummary District,
    LocationSummary Province)
{
    /// <summary>Dilim 36: işletmenin yayımladığı numara ve özellikler. Boş alan "bilinmiyor".</summary>
    public string? Phone { get; init; }

    public VenueCover? Cover { get; init; }
    public IReadOnlyList<int> TeamSizes { get; init; } = [];
    public bool? HasShower { get; init; }
    public bool? HasParking { get; init; }
}
