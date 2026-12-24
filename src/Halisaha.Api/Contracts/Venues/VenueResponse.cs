using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Venues;

/// <summary>
/// Saha cevabı (liste elemanı ve detay aynı): <c>{ id, name, address, latitude, longitude, isActive,
/// district: { id, name }, province: { id, name }, phone, features: { cover, teamSizes, hasShower, hasParking } }</c>. Bilinmeyen özellik
/// <c>null</c> (<c>teamSizes</c> boş liste).
/// </summary>
public sealed record VenueResponse(
    int Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    bool IsActive,
    LocationResponse District,
    LocationResponse Province,
    string? Phone,
    VenueFeaturesResponse Features)
{
    public static VenueResponse From(VenueResult venue) => new(
        venue.Id,
        venue.Name,
        venue.Address,
        venue.Latitude,
        venue.Longitude,
        venue.IsActive,
        new LocationResponse(venue.District.Id, venue.District.Name),
        new LocationResponse(venue.Province.Id, venue.Province.Name),
        venue.Phone,
        VenueFeaturesResponse.From(venue));
}

public sealed record VenueFeaturesResponse(VenueCover? Cover, IReadOnlyList<int> TeamSizes, bool? HasShower, bool? HasParking)
{
    public static VenueFeaturesResponse From(VenueResult venue) => new(venue.Cover, venue.TeamSizes, venue.HasShower, venue.HasParking);
}

/// <summary><c>POST /api/venues</c> cevabı: yalnızca yeni Id; sahanın kendisi <c>Location</c> adresinden okunur.</summary>
public sealed record VenueCreatedResponse(int Id);
