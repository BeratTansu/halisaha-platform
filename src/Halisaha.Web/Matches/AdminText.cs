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
        _ when error?.Status == System.Net.HttpStatusCode.Forbidden => "Bu işlem yalnızca yöneticiler için.",
        _ => "İşlem yapılamadı. Biraz sonra tekrar dene.",
    };

    /// <summary>"1.240": binlik ayırıcı nokta. Kültür verisine bağlı değil (MatchText'teki gibi).</summary>
    public static string Number(int value) =>
        value.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.');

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
