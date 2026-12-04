using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>
/// Maç ekranlarının Türkçe metinleri tek yerde (Dilim 13): kart, rozet ve detay aynı kelimeyi kullanır. Kültür
/// verisine (tr-TR) bağlı değil: gün ve ay adları burada yazılı, WebAssembly'de hangi kültür verisi yüklenirse yüklensin
/// aynı çıkar.
/// </summary>
public static class MatchText
{
    private static readonly string[] Days = ["Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt"];
    private static readonly string[] Months = ["Oca", "Şub", "Mar", "Nis", "May", "Haz", "Tem", "Ağu", "Eyl", "Eki", "Kas", "Ara"];

    /// <summary>
    /// "Bugün 20:00", "Yarın 21:30", "Dün 19:00", "Cmt 6 Ara · 19:00"; başka yılda "6 Ara 2027 · 19:00". API UTC verir
    /// (Karar 12); gün karşılaştırması da gösterim de kullanıcının saat diliminde yapılır.
    /// </summary>
    public static string When(DateTimeOffset startsAt, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var zone = clock.LocalTimeZone;
        var local = TimeZoneInfo.ConvertTime(startsAt, zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var day = DateOnly.FromDateTime(local.DateTime);
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);

        if (day == today)
        {
            return $"Bugün {time}";
        }

        if (day == today.AddDays(1))
        {
            return $"Yarın {time}";
        }

        if (day == today.AddDays(-1))
        {
            return $"Dün {time}";
        }

        return day.Year == today.Year
            ? $"{Days[(int)day.DayOfWeek]} {day.Day} {Months[day.Month - 1]} · {time}"
            : $"{day.Day} {Months[day.Month - 1]} {day.Year} · {time}";
    }

    /// <summary>"3 kişi eksik"; yer kalmadıysa "Dolu".</summary>
    public static string Missing(int missingPlayers) => missingPlayers > 0 ? $"{missingPlayers} kişi eksik" : "Dolu";

    public static string Type(MatchType type) => type switch
    {
        MatchType.Mixed => "Karma",
        MatchType.WithOpponent => "Rakipli",
        _ => type.ToString(),
    };

    /// <summary>"1,1 km": Türkçe ondalık virgül, kültür verisine bakmadan.</summary>
    public static string Distance(double km) => km.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " km";

    public static string State(MatchState state) => state switch
    {
        MatchState.Open => "Açık",
        MatchState.Full => "Dolu",
        MatchState.Started => "Başladı",
        MatchState.WithoutResult => "Sonuçsuz",
        MatchState.Completed => "Tamamlandı",
        MatchState.Cancelled => "İptal edildi",
        _ => state.ToString(),
    };

    /// <summary>Durum rozetinin rengi: açık yeşil, dolu açık yeşil, iptal kırmızı, bitmişler gri.</summary>
    public static string StateClass(MatchState state) => state switch
    {
        MatchState.Open => "badge-solid",
        MatchState.Full => "badge-green",
        MatchState.Cancelled => "badge-red",
        _ => "badge-gray",
    };

    /// <summary>Geçmiş maçta kendi yoklamam (G3: yalnızca kendiminki gelir).</summary>
    public static string Attendance(Attendance? attendance) => attendance switch
    {
        Api.Attendance.Present => "Geldin",
        Api.Attendance.Absent => "Gelmedin",
        _ => "Yoklama girilmedi",
    };

    /// <summary>Aramadaki rozet (karar 2B); ilişki yoksa ya da reddedildiyse rozet yok.</summary>
    public static string? Relation(ViewerRelation? relation) => relation switch
    {
        ViewerRelation.Organizer => "Senin maçın",
        ViewerRelation.Participant => "Kadrodasın",
        ViewerRelation.Invited => "Davet var",
        ViewerRelation.Applicant => "Başvurdun",
        _ => null,
    };

    /// <summary>
    /// Bir hatanın Türkçe metni: API'nin İngilizce mesajı gösterilmez, koda bakılır (Dilim 12 kuralı). Bilinmeyen kod
    /// genel metne düşer; kod yoksa ama ulaşılamadıysa "bağlantı yok".
    /// </summary>
    public static string Problem(bool unreachable, ApiError? error) => (unreachable, error?.Code) switch
    {
        (true, _) => "Sunucuya ulaşılamadı. Bağlantını kontrol edip tekrar dene.",
        (_, "match.not_found") => "Bu maç bulunamadı.",
        (_, "match.full") => "Maç doldu.",
        (_, "match.started") => "Maç başladı; artık değişiklik yapılamaz.",
        (_, "match.not_open") => "Maç artık açık değil.",
        (_, "match.already_participant") => "Zaten kadrodasın.",
        (_, "match.not_participant") => "Kadroda değilsin.",
        (_, "request.not_found") => "Bu istek bulunamadı.",
        (_, "request.pending_exists") => "Bu maç için bekleyen bir isteğin var.",
        (_, "request.rejected_before") => "Bu maça başvurun daha önce kabul edilmedi.",
        (_, "request.not_pending") => "Bu istek artık beklemiyor.",
        (_, "match.player_profile_required") => "Bunun için oyuncu profilin olmalı.",
        (_, "match.search_area_required") => "Aramak için bir ilçe seç.",
        (_, "system.concurrency_conflict") => "Aynı anda başka bir işlem yapıldı. Tekrar dene.",
        _ => "Bir şeyler ters gitti. Tekrar dene.",
    };

    public static string Problem<T>(ApiResult<T> result)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(result);
        return Problem(result.Unreachable, result.Error);
    }

    public static string Problem(ApiResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Problem(result.Unreachable, result.Error);
    }
}
