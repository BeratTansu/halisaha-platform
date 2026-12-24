using FluentValidation;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Venues;

/// <summary>Sahayı oluşturan ve güncelleyen komutların ortak alanları; doğrulama kuralları tek yerde.</summary>
public interface IVenueDetails
{
    string Name { get; }
    string Address { get; }
    double? Latitude { get; }
    double? Longitude { get; }
    int DistrictId { get; }

    /// <summary>Dilim 36: telefon ve özellikler, hepsi isteğe bağlı; kuralları domain'de (Venue.SetAmenities).</summary>
    string? Phone { get; }
    VenueCover? Cover { get; }
    IReadOnlyList<int>? TeamSizes { get; }
    bool? HasShower { get; }
    bool? HasParking { get; }
}

/// <summary>
/// Yalnızca isteğin şekli (Register ile aynı ilke). Bilerek burada olmayanlar: koordinat aralığı (domain'in kuralı,
/// Venue), ilçenin varlığı (veritabanı gerektirir, handler kontrol eder). Uzunluk yalnızca burada; veritabanında
/// kolon <c>text</c> (Karar 10'daki Description ilkesi).
/// </summary>
public sealed class VenueDetailsValidator : AbstractValidator<IVenueDetails>
{
    public const int MaxNameLength = 100;
    public const int MaxAddressLength = 250;

    public VenueDetailsValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(v => v.Name).NotEmpty().MaximumLength(MaxNameLength);
        RuleFor(v => v.Address).NotEmpty().MaximumLength(MaxAddressLength);

        // double? + NotNull: düz double olsaydı alanı unutan istek 0,0 (Gine Körfezi, geçerli bir koordinat)
        // olarak kaydedilirdi. Eksik alan sessizce yanlış veriye dönmesin, 400 olsun.
        RuleFor(v => v.Latitude).NotNull();
        RuleFor(v => v.Longitude).NotNull();
    }
}
