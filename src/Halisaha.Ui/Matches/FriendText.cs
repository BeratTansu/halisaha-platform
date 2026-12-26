using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Matches;

/// <summary>Arkadaşlık ekranlarının Türkçe metinleri ve API hata kodlarının karşılığı (Dilim 26).</summary>
public static class FriendText
{
    /// <summary>"Ahmet Y." → "AY" (yuvarlakta baş harfler).</summary>
    public static string Initials(string displayName)
    {
        if (displayName.StartsWith('+'))
        {
            return displayName; // adsız +1 (Dilim 29)
        }

        var letters = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpper(part[0], System.Globalization.CultureInfo.GetCultureInfo("tr-TR")))
            .Take(2);
        return new string([.. letters]);
    }

    /// <summary>"Mert K." → "Mert" (kartta "Mert bu maçta").</summary>
    public static string FirstName(string displayName) =>
        displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? displayName;

    /// <summary>V5 A: "Mert bu maçta" ya da "Mert ve 2 arkadaşın bu maçta".</summary>
    public static string InMatch(string firstName, int count) =>
        count <= 1 ? $"{FirstName(firstName)} bu maçta" : $"{FirstName(firstName)} ve {count - 1} arkadaşın bu maçta";

    public static string Reason(ReportReason reason) => reason switch
    {
        ReportReason.Harassment => "Taciz ya da hakaret",
        ReportReason.FakeAccount => "Sahte hesap",
        ReportReason.NoShow => "Maça gelmiyor",
        _ => "Diğer",
    };

    public static string Side(PlayingSide side) => side switch
    {
        PlayingSide.Left => "Sol",
        PlayingSide.Right => "Sağ",
        PlayingSide.Center => "Orta",
        _ => "Fark etmez",
    };

    /// <summary>"3 Kasım'dan beri", "14 Aralık'tan beri" (ay adıyla; ayrılma eki ayın son sesine göre).</summary>
    public static string Since(DateTimeOffset since)
    {
        var local = since.ToOffset(TimeSpan.FromHours(3));
        var (name, suffix) = Months[local.Month - 1];
        return $"{local.Day} {name}'{suffix} beri";
    }

    // Ünsüz yumuşaması ve ünlü uyumu ay adı başına sabit: tablo, kural motorundan kısa ve doğru.
    private static readonly (string Name, string Suffix)[] Months =
    [
        ("Ocak", "tan"), ("Şubat", "tan"), ("Mart", "tan"), ("Nisan", "dan"), ("Mayıs", "tan"), ("Haziran", "dan"),
        ("Temmuz", "dan"), ("Ağustos", "tan"), ("Eylül", "den"), ("Ekim", "den"), ("Kasım", "dan"), ("Aralık", "tan"),
    ];

    /// <summary>Komutun hata metni: önce arkadaşlık kodları, sonra genel metinler (bağlantı yok, oturum…).</summary>
    public static string Of(ApiResult result) =>
        result.Unreachable ? MatchText.Problem(true, null) : Problem(result.Error?.Code) ?? MatchText.Problem(false, result.Error);

    public static string Of<T>(ApiResult<T> result)
        where T : class =>
        result.Unreachable ? MatchText.Problem(true, null) : Problem(result.Error?.Code) ?? MatchText.Problem(false, result.Error);

    /// <summary>Hata kodunun Türkçe karşılığı; bilinmeyen kod için null (çağıran genel metni seçer).</summary>
    public static string? Problem(string? code) => code switch
    {
        "friend.self" => "Kendini arkadaş olarak ekleyemezsin.",
        "friend.already_friends" => "Zaten arkadaşsınız.",
        "friend.request_pending" => "Bu oyuncuya zaten istek gönderdin; cevabını bekliyorsun.",
        "friend.request_unavailable" => "Şu an bu oyuncuya istek gönderilemiyor.",
        "friend.limit_reached" => "Arkadaş sınırına ulaşıldı (500).",
        "friend.too_many_requests" => "Son bir saatte çok istek gönderdin. Biraz sonra dene.",
        "friend.request_not_found" => "Bu istek artık yok.",
        "friend.not_found" => "Bu oyuncu arkadaş listende değil.",
        "friend.link_invalid" => "Bu davet bağlantısı artık geçerli değil.",
        "player.invalid_code" => "Kod 8 karakter, örneğin HS-7K2Q-9MXA.",
        "player.not_found" => "Bu koda ait oyuncu yok.",
        "block.self" => "Kendini engelleyemezsin.",
        "report.self" => "Kendini bildiremezsin.",
        "report.note_too_long" => "Not en fazla 280 karakter olabilir.",
        "report.not_allowed" => "Yalnızca tanıdığın birini bildirebilirsin: arkadaşın, sana istek atan ya da son 30 günde aynı maçta olduğun biri.",
        "report.already_open" => "Bu oyuncuyu zaten bildirdin; inceleniyor.",
        "report.too_many" => "Bugün çok bildirim yaptın. Yarın yeniden dene.",
        "invitation.unavailable" => "Bu oyuncu davet edilemiyor.",
        "participant.not_found" => "Bu oyuncu artık bu maçın kadrosunda değil.",
        _ => null,
    };
}
