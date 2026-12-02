using Halisaha.Application.Commands.Venues;

namespace Halisaha.Api.Contracts.Venues;

/// <summary>
/// <c>POST /api/venues</c> ve <c>PUT /api/venues/{id}</c> gövdesi. Bilerek olmayan alanlar: <c>id</c> (veritabanı
/// üretir ya da URL'den gelir), <c>isActive</c> (yalnızca deactivate/activate eylemleri değiştirir), actor (token'dan).
/// İstemci bunları JSON'a eklese de bağlanacak bir yer yok, yok sayılır (mass assignment'a karşı; testli).
/// Koordinatlar <c>double?</c>: eksik alan 0,0 olmasın, doğrulama 400 versin.
/// </summary>
public sealed record VenueRequest(string? Name, string? Address, double? Latitude, double? Longitude, int DistrictId)
{
    public CreateVenueCommand ToCreateCommand(Guid actorId) =>
        new(actorId, Name ?? string.Empty, Address ?? string.Empty, Latitude, Longitude, DistrictId);

    public UpdateVenueCommand ToUpdateCommand(Guid actorId, int venueId) =>
        new(actorId, venueId, Name ?? string.Empty, Address ?? string.Empty, Latitude, Longitude, DistrictId);
}
