using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Queries.Venues;

namespace Halisaha.Api.Contracts.Venues;

/// <summary>
/// Saha cevabı (liste elemanı ve detay aynı): <c>{ id, name, address, latitude, longitude, isActive,
/// district: { id, name }, province: { id, name } }</c>.
/// </summary>
public sealed record VenueResponse(
    int Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    bool IsActive,
    LocationResponse District,
    LocationResponse Province)
{
    public static VenueResponse From(VenueResult venue) => new(
        venue.Id,
        venue.Name,
        venue.Address,
        venue.Latitude,
        venue.Longitude,
        venue.IsActive,
        new LocationResponse(venue.District.Id, venue.District.Name),
        new LocationResponse(venue.Province.Id, venue.Province.Name));
}

/// <summary><c>POST /api/venues</c> cevabı: yalnızca yeni Id; sahanın kendisi <c>Location</c> adresinden okunur.</summary>
public sealed record VenueCreatedResponse(int Id);
