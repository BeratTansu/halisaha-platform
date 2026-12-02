using Halisaha.Application.Queries.GetMe;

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
    LocationSummary Province);
