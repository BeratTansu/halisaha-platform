using Halisaha.Application.Commands.Venues;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Venues;

/// <summary>
/// <c>POST /api/venues</c> ve <c>PUT /api/venues/{id}</c> gövdesi. Bilerek olmayan alanlar: <c>id</c> (veritabanı
/// üretir ya da URL'den gelir), <c>isActive</c> (yalnızca deactivate/activate eylemleri değiştirir), actor (token'dan).
/// İstemci bunları JSON'a eklese de bağlanacak bir yer yok, yok sayılır (mass assignment'a karşı; testli).
/// Koordinatlar <c>double?</c>: eksik alan 0,0 olmasın, doğrulama 400 versin.
/// </summary>
public sealed record VenueRequest(string? Name, string? Address, double? Latitude, double? Longitude, int DistrictId)
{
    /// <summary>
    /// Dilim 36, hepsi isteğe bağlı: işletmenin yayımladığı numara (sahibinin kişisel numarası değil), <c>cover</c> Open | Covered | Both,
    /// <c>teamSizes</c> [6, 7] (kaça kaç), duş ve otopark. Verilmeyen alan "bilinmiyor" olur.
    /// </summary>
    public string? Phone { get; init; }

    public VenueCover? Cover { get; init; }
    public IReadOnlyList<int>? TeamSizes { get; init; }
    public bool? HasShower { get; init; }
    public bool? HasParking { get; init; }

    /// <summary>Yalnızca POST: saha bu öneriden ekleniyor; öneri onaylanır.</summary>
    public Guid? SuggestionId { get; init; }

    public CreateVenueCommand ToCreateCommand(Guid actorId) =>
        new(actorId, Name ?? string.Empty, Address ?? string.Empty, Latitude, Longitude, DistrictId)
        {
            Phone = Phone, Cover = Cover, TeamSizes = TeamSizes, HasShower = HasShower, HasParking = HasParking, SuggestionId = SuggestionId,
        };

    public UpdateVenueCommand ToUpdateCommand(Guid actorId, int venueId) =>
        new(actorId, venueId, Name ?? string.Empty, Address ?? string.Empty, Latitude, Longitude, DistrictId)
        {
            Phone = Phone, Cover = Cover, TeamSizes = TeamSizes, HasShower = HasShower, HasParking = HasParking,
        };
}
