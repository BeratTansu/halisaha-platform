using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Yönetici ekranlarının metinleri (Dilim 26 Parti 2). Sunucunun İngilizce mesajı gösterilmez; koda göre Türkçe cümle.</summary>
public static class AdminText
{
    public static string Of(ApiError? error, bool unreachable) => (unreachable, error?.Code) switch
    {
        (true, _) => "Sunucuya ulaşılamadı. Bağlantını kontrol edip tekrar dene.",
        (_, "suspension.note_required") => "İç not yaz: neden askıya alıyorsun?",
        (_, "suspension.note_too_long") => "İç not en fazla 280 karakter olabilir.",
        (_, "suspension.already_active") => "Bu hesap zaten askıda.",
        (_, "suspension.not_active") => "Bu hesap askıda değil.",
        (_, "profile.deleted") => "Bu hesap silinmiş.",
        (_, "player.not_found") => "Bu oyuncu bulunamadı.",
        (_, "venue.not_found") => "Bu saha bulunamadı.",
        (_, "match.not_found") => "Bu maç bulunamadı.",
        (_, "venue_suggestion.not_found") => "Bu öneri bulunamadı.",
        (_, "venue_suggestion.already_decided") => "Bu öneriye zaten karar verilmiş.",
        _ when error?.Status == System.Net.HttpStatusCode.Forbidden => "Bu işlem yalnızca yöneticiler için.",
        _ => "İşlem yapılamadı. Biraz sonra tekrar dene.",
    };

    /// <summary>"1.240": binlik ayırıcı nokta. Kültür verisine bağlı değil (MatchText'teki gibi).</summary>
    public static string Number(int value) =>
        value.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.');

    /// <summary>"24 Ara 2026".</summary>
    public static string Date(DateTimeOffset at, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, clock.LocalTimeZone).DateTime);
        return $"{MatchText.ShortDate(day)} {day.Year}";
    }

    /// <summary>"1–25 / 140" ya da tek sayfaysa "12 üye".</summary>
    public static string Range(int page, int pageSize, int shown, int total, string noun)
    {
        var first = (page - 1) * pageSize + 1;
        return total <= pageSize ? $"{Number(total)} {noun}" : $"{Number(first)}–{Number(first + shown - 1)} / {Number(total)}";
    }

    /// <summary>İşlem kaydında yapılan iş: "Sahayı kapattı".</summary>
    public static string Action(AdminActionType type) => type switch
    {
        AdminActionType.VenueCreated => "Saha ekledi",
        AdminActionType.VenueUpdated => "Sahayı düzenledi",
        AdminActionType.VenueClosed => "Sahayı kapattı",
        AdminActionType.VenueReopened => "Sahayı yeniden açtı",
        AdminActionType.MemberSuspended => "Üyeyi askıya aldı",
        AdminActionType.SuspensionLifted => "Askıyı kaldırdı",
        AdminActionType.ReportReviewed => "Şikâyeti inceledi",
        AdminActionType.SuggestionApproved => "Öneriden saha ekledi",
        AdminActionType.SuggestionDeclined => "Saha önerisini kapattı",
        AdminActionType.SquadNameReset => "Takım adını sıfırladı",
        AdminActionType.SquadClosed => "Takımı kapattı",
        AdminActionType.SquadReportDismissed => "Takım adını sorunsuz buldu",
        _ => "İşlem",
    };

    /// <summary>"name,phone" → "Ad, telefon".</summary>
    public static string ChangedFields(string detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var names = detail.Split(',').Select(field => field switch
        {
            "name" => "ad",
            "address" => "adres",
            "location" => "konum",
            "district" => "ilçe",
            "phone" => "telefon",
            "features" => "özellikler",
            _ => field,
        });
        return "Değişen: " + string.Join(", ", names);
    }

    /// <summary>"Mert Kaya askıya alındı. 1 maç iptal edildi, 2 maçtan çıktı."</summary>
    public static string Suspended(string name, SuspensionDone done)
    {
        ArgumentNullException.ThrowIfNull(done);
        var parts = new List<string>();
        if (done.CancelledMatches > 0)
        {
            parts.Add($"{done.CancelledMatches} maç iptal edildi");
        }

        if (done.LeftMatches > 0)
        {
            parts.Add($"{done.LeftMatches} maçtan çıktı");
        }

        return parts.Count == 0 ? $"{name} askıya alındı." : $"{name} askıya alındı. {string.Join(", ", parts)}.";
    }
}
