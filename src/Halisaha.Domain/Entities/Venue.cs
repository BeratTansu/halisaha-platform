using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>A pitch. Never deleted; deactivated instead so past matches keep their venue.</summary>
public class Venue
{
    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public int DistrictId { get; private set; }
    public District? District { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>
    /// İşletmenin yayımladığı numara (Dilim 36b), isteğe bağlı; giriş yapan herkes görür. Sahibinin kişisel numarası buraya yazılmaz.
    /// Biçimi <see cref="VenuePhones"/>.
    /// </summary>
    public string? Phone { get; private set; }

    /// <summary>Özellikler (Dilim 36c). Hepsi isteğe bağlı: boş "yok" değil "bilinmiyor" demek, oyuncuya da öyle gösterilir.</summary>
    public VenueCover? Cover { get; private set; }

    /// <summary>"Kaça kaç" oynanır: işletmedeki sahaların takım büyüklükleri, küçükten büyüğe. Boş: bilinmiyor.</summary>
    public int[] TeamSizes { get; private set; } = [];

    public bool? HasShower { get; private set; }
    public bool? HasParking { get; private set; }

    private Venue() { } // EF Core

    public Venue(string name, string address, double latitude, double longitude, int districtId)
    {
        SetDetails(name, address, latitude, longitude, districtId);
        IsActive = true;
    }

    public void SetDetails(string name, string address, double latitude, double longitude, int districtId)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw DomainException.Validation("venue.name_required", "Venue name is required.");

        // Dilim 6: oyuncu sahayı bulabilmeli; koordinat tek başına yetmez. null da burada yakalanır (önceden
        // Trim() NullReferenceException verirdi).
        if (string.IsNullOrWhiteSpace(address))
            throw DomainException.Validation("venue.address_required", "Venue address is required.");

        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            throw DomainException.Validation("venue.invalid_coordinates", "Coordinates are out of range.");

        Name = name.Trim();
        Address = address.Trim();
        Latitude = latitude;
        Longitude = longitude;
        DistrictId = districtId;
    }

    /// <summary>Telefon ve özellikler (Dilim 36), birlikte ve tam güncelleme: verilmeyen alan boşalır.</summary>
    public void SetAmenities(string? phone, VenueCover? cover, IReadOnlyCollection<int> teamSizes, bool? hasShower, bool? hasParking)
    {
        ArgumentNullException.ThrowIfNull(teamSizes);
        if (cover is { } value && !Enum.IsDefined(value))
            throw DomainException.Validation("venue.invalid_cover", "Cover must be one of the defined values.");

        if (teamSizes.Any(size => size is < MatchRules.MinTeamSize or > MatchRules.MaxTeamSize))
            throw DomainException.Validation(
                "venue.invalid_team_size", $"Team sizes must be between {MatchRules.MinTeamSize} and {MatchRules.MaxTeamSize}.");

        var normalized = VenuePhones.Normalize(phone); // fırlatabilir: ilk değişiklikten önce
        Phone = normalized;
        Cover = cover;
        TeamSizes = [.. teamSizes.Distinct().Order()];
        HasShower = hasShower;
        HasParking = hasParking;
    }

    public void Deactivate() => IsActive = false;
    public void Activate() => IsActive = true;
}