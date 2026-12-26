using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Sahanın metinleri ve bağlantıları (Dilim 36): telefon biçimi, özellikler, yol tarifi.</summary>
public static class VenueText
{
    /// <summary>"02165551234" → "0216 555 12 34", "4441234" → "444 12 34". Başka uzunluk olduğu gibi.</summary>
    public static string Phone(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return digits.Length switch
        {
            11 => $"{digits[..4]} {digits[4..7]} {digits[7..9]} {digits[9..]}",
            7 => $"{digits[..3]} {digits[3..5]} {digits[5..]}",
            _ => digits,
        };
    }

    /// <summary>
    /// Google Haritalar'da sahaya rota: telefonda uygulama, bilgisayarda site açılır. Yalnızca varış noktası yazar; çıkış noktasını
    /// Haritalar kendisi bulur, oyuncunun konumu bize gelmez.
    /// </summary>
    public static string DirectionsUrl(double latitude, double longitude) =>
        string.Create(CultureInfo.InvariantCulture, $"https://www.google.com/maps/dir/?api=1&destination={latitude}%2C{longitude}");

    public static string? Cover(VenueCover? cover) => cover switch
    {
        VenueCover.Open => "Açık saha",
        VenueCover.Covered => "Kapalı saha",
        VenueCover.Both => "Açık ve kapalı saha",
        _ => null,
    };

    /// <summary>Bilinen özellikler, okunur sırayla: "Kapalı saha", "7'ye 7", "Duş var", "Otopark yok". Bilinmeyen yazılmaz.</summary>
    public static IReadOnlyList<string> Features(VenueFeatures? features)
    {
        if (features is null)
        {
            return [];
        }

        var found = new List<string>();
        if (Cover(features.Cover) is { } cover)
        {
            found.Add(cover);
        }

        found.AddRange((features.TeamSizes ?? []).Select(MatchText.Size));
        AddKnown(features.HasShower, "Duş");
        AddKnown(features.HasParking, "Otopark");
        return found;

        void AddKnown(bool? has, string name)
        {
            if (has is { } known)
            {
                found.Add($"{name} {(known ? "var" : "yok")}");
            }
        }
    }

    public static string SuggestionStatus(VenueSuggestionStatus status) => status switch
    {
        VenueSuggestionStatus.Pending => "Bekliyor",
        VenueSuggestionStatus.Approved => "Eklendi",
        VenueSuggestionStatus.AlreadyListed => "Zaten listede",
        VenueSuggestionStatus.NotVerified => "Doğrulanamadı",
        _ => status.ToString(),
    };

    public static string SuggestionBadge(VenueSuggestionStatus status) => status switch
    {
        VenueSuggestionStatus.Pending => "badge-blue",
        VenueSuggestionStatus.Approved => "badge-green",
        _ => "badge-gray",
    };

    public static string SuggestionProblem(ApiError? error, bool unreachable) => (unreachable, error?.Code) switch
    {
        (true, _) => "Sunucuya ulaşılamadı. Yazdıkların duruyor, tekrar dene.",
        (_, "venue_suggestion.already_listed") => "Bu saha zaten listede. Maç aç sayfasında ilçeyi seçince görürsün.",
        (_, "venue_suggestion.already_suggested") => "Bu sahayı zaten önerdin, bakıyoruz.",
        (_, "venue_suggestion.too_many") => "Bekleyen 5 önerin var. Onlara bakılınca yenisini önerebilirsin.",
        (_, "venue_suggestion.invalid_name") => "Sahanın adını yaz.",
        (_, "venue.district_not_found") => "İlçe bulunamadı, yeniden seç.",
        (_, "profile.required") => "Saha önermek için oyuncu hesabınla giriş yap.",
        _ => "Gönderilemedi. Biraz sonra tekrar dene.",
    };
}
