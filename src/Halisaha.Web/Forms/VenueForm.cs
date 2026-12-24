using System.Globalization;
using System.Text.RegularExpressions;
using Halisaha.Web.Api;
using Halisaha.Web.Matches;

namespace Halisaha.Web.Forms;

/// <summary>
/// Saha formu (Dilim 36a). Sınırlar sunucudakilerin (VenueDetailsValidator, Venue) kopyası, yalnızca kolaylık; son sözü sunucu söyler.
/// Konum tek alan: Google Haritalar'dan kopyalanan koordinat ya da haritanın uzun adresi yapıştırılır.
/// </summary>
public sealed partial class VenueForm
{
    public const int MaxNameLength = 100;
    public const int MaxAddressLength = 250;

    private const string LocationHelp = "Koordinatı \"40.98123, 29.02345\" gibi yapıştır.";

    public string Name { get; set; } = "";

    public string Address { get; set; } = "";

    public int? ProvinceId { get; set; }

    public int? DistrictId { get; set; }

    /// <summary>Yapıştırılan metin.</summary>
    public string Location { get; set; } = "";

    /// <summary>Dilim 36: işletmenin yayımladığı numara, yazıldığı gibi; biçimini sunucu düzeltir.</summary>
    public string Phone { get; set; } = "";

    public VenueCover? Cover { get; set; }

    /// <summary>Kaça kaç oynanıyor; sunucu sıralar.</summary>
    public HashSet<int> TeamSizes { get; } = [];

    public bool? HasShower { get; set; }

    public bool? HasParking { get; set; }

    /// <summary>Saha bir öneriden ekleniyorsa: kaydedilince öneri onaylanır.</summary>
    public Guid? SuggestionId { get; set; }

    public (double Latitude, double Longitude)? Point => ParsePoint(Location);

    public static VenueForm From(AdminVenue venue)
    {
        ArgumentNullException.ThrowIfNull(venue);
        var form = new VenueForm
        {
            Phone = venue.Phone is null ? "" : VenueText.Phone(venue.Phone),
            Cover = venue.Features?.Cover,
            HasShower = venue.Features?.HasShower,
            HasParking = venue.Features?.HasParking,
            Name = venue.Name,
            Address = venue.Address,
            ProvinceId = venue.Province.Id,
            DistrictId = venue.District.Id,
            Location = Format((venue.Latitude, venue.Longitude)),
        };
        form.TeamSizes.UnionWith(venue.Features?.TeamSizes ?? []);
        return form;
    }

    /// <summary>Öneriden (Dilim 36c): ad ve ilçe dolu gelir, oyuncunun yazdığı yer notu sayfada görünür; adresi ve konumu yönetici girer.</summary>
    public static VenueForm From(AdminVenueSuggestion suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        return new VenueForm
        {
            Name = suggestion.Name,
            ProvinceId = suggestion.Province.Id,
            DistrictId = suggestion.District.Id,
            SuggestionId = suggestion.Id,
        };
    }

    /// <summary>
    /// "40.98, 29.03"; Haritalar adresinde işaretli yer (<c>!3d…!4d…</c>), yoksa ekranın ortası (<c>@40.98,29.03</c>) ya da
    /// <c>q=40.98,29.03</c>. Kısa bağlantı (maps.app.goo.gl) koordinat taşımaz: <c>null</c>.
    /// </summary>
    public static (double Latitude, double Longitude)? ParsePoint(string? text)
    {
        var trimmed = (text ?? "").Trim();
        Match[] tries = trimmed.Contains("://", StringComparison.Ordinal)
            ? [PinPattern().Match(trimmed), ViewPattern().Match(trimmed), QueryPattern().Match(trimmed)]
            : [PlainPattern().Match(trimmed)];
        return tries.FirstOrDefault(m => m.Success) is { } match
            && double.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
            && double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
                ? (latitude, longitude)
                : null;
    }

    /// <summary>"ÇAĞDAŞ Arena" ile "Cagdas arena" aynı ad: harf büyüklüğüne ve Türkçe işaretlere bakmaz.</summary>
    public static bool IsSameName(string one, string other) => Fold(one) == Fold(other);

    private static string Fold(string name)
    {
        const string from = "ÇçĞğİIıÖöŞşÜüÂâ", to = "ccggiiioossuuaa";
        ArgumentNullException.ThrowIfNull(name);
        return string.Concat(name.Trim().Select(c => from.IndexOf(c, StringComparison.Ordinal) is >= 0 and var i ? to[i] : c)).ToLowerInvariant();
    }

    public static string Format((double Latitude, double Longitude) point) =>
        string.Create(CultureInfo.InvariantCulture, $"{point.Latitude}, {point.Longitude}");

    /// <summary>Alan adı → Türkçe mesaj. Boşsa istek gönderilir.</summary>
    public Dictionary<string, string> Validate()
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(Name))
        {
            errors[nameof(Name)] = "Sahanın adını yaz.";
        }

        if (DistrictId is null)
        {
            errors[nameof(DistrictId)] = "İl ve ilçe seç.";
        }

        if (string.IsNullOrWhiteSpace(Address))
        {
            errors[nameof(Address)] = "Adresi yaz: oyuncular sahayı bununla bulur.";
        }

        if (string.IsNullOrWhiteSpace(Location))
        {
            errors[nameof(Location)] = "Konumu yapıştır.";
        }
        else if (Point is null)
        {
            errors[nameof(Location)] = Location.Contains("goo.gl", StringComparison.OrdinalIgnoreCase)
                ? "Kısa bağlantıda koordinat yok. " + LocationHelp
                : "Koordinat bulunamadı. " + LocationHelp;
        }

        return errors;
    }

    /// <summary>Sunucunun reddi: alan ve Türkçe metin; alanı olmayan red formun üstüne (<c>""</c>).</summary>
    public static Dictionary<string, string> ErrorsFrom(ApiError? error, bool unreachable)
    {
        var (field, text) = (unreachable, error?.Code) switch
        {
            (true, _) => ("", "Sunucuya ulaşılamadı. Yazdıkların duruyor, tekrar dene."),
            (_, "venue.outside_turkey") => (nameof(Location), "Bu nokta Türkiye'nin dışında. Önce enlem (36–42), sonra boylam (26–45) gelmeli."),
            (_, "venue.invalid_coordinates") => (nameof(Location), "Bu koordinat geçersiz. " + LocationHelp),
            (_, "venue.district_not_found") => (nameof(DistrictId), "İlçe bulunamadı, yeniden seç."),
            (_, "venue.name_required") => (nameof(Name), "Sahanın adını yaz."),
            (_, "venue.address_required") => (nameof(Address), "Adresi yaz: oyuncular sahayı bununla bulur."),
            (_, "venue.invalid_phone") => (nameof(Phone), "Türkiye numarası yaz: 0216 555 12 34, 0532 111 22 33 ya da 444 12 34."),
            (_, "venue_suggestion.already_decided") => ("", "Bu öneriye bu arada karar verilmiş. Öneriler sayfasına dön."),
            (_, "venue_suggestion.not_found") => ("", "Bu öneri artık yok. Öneriler sayfasına dön."),
            (_, "venue.not_found") => ("", "Bu saha bulunamadı."),
            (_, "validation.failed") when error!.HasFieldError("name") => (nameof(Name), $"Ad en fazla {MaxNameLength} karakter olabilir."),
            (_, "validation.failed") when error!.HasFieldError("address") => (nameof(Address), $"Adres en fazla {MaxAddressLength} karakter olabilir."),
            _ => ("", "Kaydedilemedi. Biraz sonra tekrar dene."),
        };
        return new Dictionary<string, string> { [field] = text };
    }

    public object ToRequest() => new
    {
        name = Name.Trim(),
        address = Address.Trim(),
        latitude = Point?.Latitude,
        longitude = Point?.Longitude,
        districtId = DistrictId,
        phone = string.IsNullOrWhiteSpace(Phone) ? null : Phone.Trim(),
        cover = Cover,
        teamSizes = TeamSizes.Order().ToList(),
        hasShower = HasShower,
        hasParking = HasParking,
        suggestionId = SuggestionId,
    };

    [GeneratedRegex(@"^\(?\s*(-?\d{1,3}\.\d+)\s*[,;\s]\s*(-?\d{1,3}\.\d+)\s*\)?$")]
    private static partial Regex PlainPattern();

    [GeneratedRegex(@"!3d(-?\d{1,3}\.\d+)!4d(-?\d{1,3}\.\d+)")]
    private static partial Regex PinPattern();

    [GeneratedRegex(@"@(-?\d{1,3}\.\d+),(-?\d{1,3}\.\d+)")]
    private static partial Regex ViewPattern();

    [GeneratedRegex(@"[?&](?:q|query|ll)=(-?\d{1,3}\.\d+)(?:,|%2C)(-?\d{1,3}\.\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex QueryPattern();
}
