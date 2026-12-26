using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Rakip bulmanın Türkçesi (Karar 42, Paket 2), tek yerde.</summary>
public static class OpponentText
{
    private static readonly string[] Days = ["Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi"];

    /// <summary>"Yarın akşam", "Perşembe gece", "Pazar"; bir haftadan uzaksa tarihle: "14 Ocak akşam".</summary>
    public static string When(DateOnly day, AvailabilitySlot slot, DateOnly today)
    {
        var name = day == today ? "Bugün" : day == today.AddDays(1) ? "Yarın" : day < today.AddDays(7) ? Days[(int)day.DayOfWeek] : MatchText.ShortDate(day);
        return slot switch
        {
            AvailabilitySlot.Day => $"{name} gündüz",
            AvailabilitySlot.Evening => $"{name} akşam",
            AvailabilitySlot.Night => $"{name} gece",
            _ => name,
        };
    }

    /// <summary>"Yeni takım", "4 maç", "9 maç, 5 galibiyet".</summary>
    public static string Record(SquadRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.Played == 0 ? "Yeni takım" : record.Won > 0 ? $"{record.Played} maç, {record.Won} galibiyet" : $"{record.Played} maç";
    }

    /// <summary>Onaylı skorların karnesi: "3 galibiyet, 1 beraberlik, 2 mağlubiyet"; onaylı skor yoksa <c>null</c>.</summary>
    public static string? Results(SquadRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.Won + record.Drawn + record.Lost == 0 ? null : $"{record.Won} galibiyet, {record.Drawn} beraberlik, {record.Lost} mağlubiyet";
    }

    public static string Common(int players) => $"{players} ortak oyuncunuz var. Hangi takımda oynayacaklarını kendileri seçer.";

    /// <summary>"2 saat", "35 dakika", "1 gün": teklifin ya da skorun cevap süresi.</summary>
    public static string Left(DateTimeOffset until, DateTimeOffset now) => (until - now) switch
    {
        { TotalMinutes: < 60 } left => $"{Math.Max(1, (int)left.TotalMinutes)} dakika",
        { TotalHours: < 48 } left => $"{(int)left.TotalHours} saat",
        var left => $"{(int)left.TotalDays} gün",
    };

    public static string Of(ApiResult result) => Problem(result.Error?.Code) ?? SquadText.Of(result);

    public static string Of<T>(ApiResult<T> result)
        where T : class => Problem(result.Error?.Code) ?? SquadText.Of(result);

    public static string? Problem(string? code) => code switch
    {
        "squad_offer.not_found" => "Bu teklif bulunamadı ya da senin takımına değil.",
        "squad_offer.not_open" => "Bu teklif artık geçerli değil: cevaplanmış, geri çekilmiş ya da süresi dolmuş.",
        "squad_offer.terms_changed" => "Maçının saati ya da sahası bu tekliften sonra değişti. Reddet, yeniden teklif etsinler.",
        "squad_offer.same_person" => "Teklifi gönderen kişi onu kabul edemez. Takımın başka bir yöneticisi kabul etmeli.",
        "squad_offer.same_squad" => "Bir takım kendine teklif gönderemez.",
        "squad_offer.too_late" => "Maça bir saatten az kaldı. Daha ileri bir saat seç.",
        "squad_offer.unavailable" => "Bu takıma şu an teklif gönderilemiyor.",
        "squad_offer.already_pending" => "Bu takımla aranızda cevap bekleyen bir teklif var.",
        "squad_offer.too_many_pending" => "Cevap bekleyen 5 teklifin var. Birini geri çek ya da cevabını bekle.",
        "squad_offer.cannot_counter" => "Bu, kendi maçının saati. Değiştirmek için maçı düzenle.",
        "squad_offer.not_reachable" => "Bu takıma ilanından, teklif bağlantısından ya da daha önce oynadıysanız teklif gönderebilirsin.",
        "squad_offer.link_invalid" => "Bu teklif bağlantısı artık geçerli değil. Kaptanlarından yenisini iste.",
        "squad_ad.not_found" or "squad_ad.closed" => "Bu takım artık rakip aramıyor.",
        "squad_ad.exists" => "Bu gün ve saat için zaten ilanın var.",
        "squad_ad.too_many" => "En fazla 3 açık ilanın olabilir. Birini kapat.",
        "squad_ad.day_in_past" => "Bu gün geçti. İleri bir gün seç.",
        "squad_ad.day_too_far" => "En fazla 30 gün sonrası için ilan verilebilir.",
        "match.cannot_seek_opponent" => "Yalnızca rakibi olmayan rakipli takım maçı rakip arayabilir.",
        "match.not_paired" => "Bu maçın platformda rakibi kalmadı.",
        "match.on_other_side" => "Bu oyuncu rakip takımın kadrosunda. Önce oradan çıkması gerekir.",
        "match.change_needs_agreement" => "Saat, saha ve kişi sayısı rakiple ortak. Saat ya da saha için değişiklik öner.",
        "match.not_venue_booker" => "Sahayı rakip takım tutacak.",
        "match_change.nothing_changed" => "Yeni bir saat ya da saha seç.",
        "match_change.pending" => "Rakip de değişiklik önermiş. Önce ona cevap ver.",
        "match_change.none" => "Cevaplanacak bir değişiklik önerisi kalmamış.",
        "score.already_agreed" => "Skorda zaten uzlaştınız.",
        "score.none_pending" => "Onayını bekleyen bir skor yok.",
        "stats.window_closed" => "Skor için 14 günlük süre doldu.",
        "stats.match_not_completed" => "Önce maçı tamamla.",
        "match.venue_not_found" or "match.venue_inactive" => "Bu saha artık maç açmaya kapalı. Başka saha seç.",
        "match.start_in_past" => "Bu saat geçti. İleri bir saat seç.",
        "match.start_too_far" => "En fazla 30 gün sonrası seçilebilir.",
        "match.invalid_price" => "Ücret 1 ile 5000 TL arasında tam sayı olmalı.",
        _ => null,
    };
}
