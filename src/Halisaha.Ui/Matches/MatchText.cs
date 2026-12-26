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

    /// <summary>"21 Ara".</summary>
    public static string ShortDate(DateOnly day) => $"{day.Day} {Months[day.Month - 1]}";

    /// <summary>
    /// <see cref="When"/>'ın parçaları (Dilim 15, skor tabelası saati): ("Bugün", " ", "20:00"), ("Pzt 7 Ara", " · ", "20:00").
    /// Birleşince <see cref="When"/> ile aynı metin.
    /// </summary>
    public static (string Day, string Separator, string Time) WhenParts(DateTimeOffset startsAt, TimeProvider clock)
    {
        // Saat hep sonda ve beş karakter ("20:00"); gün ile arasında " · " ya da (Bugün/Yarın/Dün) boşluk.
        var text = When(startsAt, clock);
        var day = text[..^5];
        var separator = day.EndsWith(" · ", StringComparison.Ordinal) ? " · " : " ";
        return (day[..^separator.Length], separator, text[^5..]);
    }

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
    /// <summary>"7'ye 7" (Dilim 16). Ek sayının okunuşuna göre: bir/üç/dört/beş/sekiz/on bir → 'e, iki/yedi → 'ye, altı → 'ya, dokuz/on → 'a.</summary>
    public static string Size(int teamSize)
    {
        var suffix = (teamSize % 10) switch
        {
            2 or 7 => "'ye",
            6 => "'ya",
            9 or 0 => "'a",
            _ => "'e",
        };
        return $"{teamSize}{suffix} {teamSize}";
    }

    /// <summary>
    /// Dilim 22: bu maçtaki rol, puan kartında "Bu maçta: defans · sağ". Kalecide yalnızca "kaleci"; ortadakinde "orta".
    /// </summary>
    public static string PlayedRole(Forms.Position line, Forms.PlayingSide side) =>
        Lower(Forms.AssessmentQuestions.LineText(line, side));

    /// <summary>
    /// MVP adayının adı (Dilim 22, N22-8): üye "Mert K.", adı olan +1 "Eren E. (+1)", adsız +1 "Ahmet Y.'nin +1'i".
    /// </summary>
    public static string MvpName(string? displayName, bool isGuest, string organizerName) =>
        !isGuest ? displayName ?? ""
        : displayName is { } named ? $"{named} (+1)"
        : $"{Possessive(organizerName)} +1'i";

    /// <summary>
    /// Türkçe ilgi eki, kesme işaretiyle: "Ahmet'in", "Ayşe'nin", "Ahmet Y.'nin" (kısaltma harfin adıyla okunur: "ye").
    /// Ünlü uyumu son ünlüye göre; ünlüyle biten sözcükte "n" kaynaştırması.
    /// </summary>
    public static string Possessive(string name)
    {
        var trimmed = name.Trim();
        // "Y." gibi kısaltma: harfin adı. Ünlü harf kendisi okunur ("A" → a), ünsüzler "e"yle ("be", "ye").
        var spoken = trimmed.EndsWith('.') && trimmed.Length >= 2
            ? (Vowels.Contains(Lower(trimmed[^2..^1])[0]) ? Lower(trimmed[^2..^1]) : "e")
            : Lower(trimmed);
        var lastVowel = spoken.LastOrDefault(Vowels.Contains);
        var suffix = lastVowel switch
        {
            'a' or 'ı' => "ın",
            'o' or 'u' => "un",
            'ö' or 'ü' => "ün",
            _ => "in",
        };
        var buffer = spoken.Length > 0 && Vowels.Contains(spoken[^1]) ? "n" : "";
        return $"{trimmed}'{buffer}{suffix}";
    }

    private const string Vowels = "aeıioöuü";

    /// <summary>Türkçe küçük harf, kültür verisi olmadan (tarayıcıda kültür verisi yüklenmeyebilir): I → ı, İ → i.</summary>
    private static string Lower(string text) => text.Replace('I', 'ı').Replace('İ', 'i').ToLowerInvariant();

    /// <summary>Dilim 22: "12 maç · 3 kez MVP"; MVP yoksa yalnızca "12 maç".</summary>
    public static string Record(int matches, int mvps) => mvps > 0 ? $"{matches} maç · {mvps} kez MVP" : $"{matches} maç";

    public static string Missing(int missingPlayers) => missingPlayers > 0 ? $"{missingPlayers} kişi eksik" : "Dolu";

    /// <summary>Öneri gerekçesinin etiketi (Dilim 20, karar 20-5). Oyuncuya "sen" diye konuşur.</summary>
    public static string Reason(FitReason reason) => reason switch
    {
        FitReason.GoalkeeperNeeded => "Kaleci lazım",
        FitReason.SimilarLevel => "Seviyene yakın",
        FitReason.SameDistrict => "Senin ilçende",
        FitReason.KnowsSomeone => "Tanıdığın var",
        FitReason.UsualTime => "Genelde bu saatte",
        FitReason.AlmostFull => "Dolmak üzere",
        FitReason.SameProvince => "Senin ilinde",
        FitReason.DefenderNeeded => "Defans lazım",
        FitReason.MidfielderNeeded => "Orta saha lazım",
        FitReason.ForwardNeeded => "Forvet lazım",
        FitReason.Available => "Müsait olduğun saatte",
        _ => reason.ToString(),
    };

    public static string Type(MatchType type) => type switch
    {
        MatchType.Mixed => "Karma",
        MatchType.WithOpponent => "Rakipli",
        _ => type.ToString(),
    };

    /// <summary>
    /// "1,1 km": Türkçe ondalık virgül, kültür verisine bakmadan. 100 metreden yakını "0,0 km" yerine "100 m'den yakın"
    /// (Dilim 15): yuvarlanınca sıfır görünen mesafe "yanlış hesap" gibi okunuyordu.
    /// </summary>
    /// <summary>Kişi başı ücret (Dilim 34): "Kişi başı 350 TL", "Kişi başı 1.250 TL". Ayırıcı elle: tarayıcıda Türkçe kültür yüklü değil.</summary>
    public static string Price(int lira) =>
        $"Kişi başı {lira.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.')} TL";

    public static string Distance(double km) => km < 0.1
        ? "100 m'den yakın"
        : km.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " km";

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

    /// <summary>
    /// Durum rozetinin rengi (Dilim 15, renk = anlam): açık yeşil, iptal kırmızı, dolu ve bitmişler gri. Dolu rengi
    /// ("badge-solid") yalnızca senin yapacağın işe ayrıldı.
    /// </summary>
    public static string StateClass(MatchState state) => state switch
    {
        MatchState.Open => "badge-green",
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
        (_, "invitation.unavailable") => "Bu oyuncu davet edilemiyor.",
        (_, "request.rejected_before") => "Bu maça başvurun daha önce kabul edilmedi.",
        (_, "request.removed_before") => "Organizatör seni bu maçın kadrosundan çıkardı; yeniden başvuramazsın.",
        (_, "request.not_pending") => "Bu istek artık beklemiyor.",
        (_, "match.player_profile_required") => "Bunun için oyuncu profilin olmalı.",
        (_, "match.search_area_required") => "Aramak için bir ilçe seç.",
        (_, "system.concurrency_conflict") => "Aynı anda başka bir işlem yapıldı. Tekrar dene.",
        // Dilim 27: müsaitlik ve havuz.
        (_, "availability.profile_required") => "Müsait olmak için oyuncu profilin olmalı.",
        (_, "availability.not_repeating") => "Yalnızca haftalık müsaitlik uzatılabilir.",
        (_, "availability.not_found") => "Müsaitliğin bitmiş. Yeniden müsait olabilirsin.",
        (_, "invitation.pool_limit") => "Bu oyuncuya son 24 saatte havuzdan davet gönderdin. Yarın tekrar deneyebilirsin.",
        // Organizatör ekranları (Dilim 14).
        (_, "invitation.limit_reached") => "Boş yer kadar davet gönderebilirsin. Bir daveti geri al ya da yer aç.",
        (_, "invitation.not_teammate") => "Bu oyuncuyu yalnızca oyuncu koduyla davet edebilirsin.",
        (_, "player.not_found") => "Bu koda sahip bir oyuncu yok.",
        (_, "player.invalid_code") => "Kod HS-XXXX-XXXX biçiminde olmalı.",
        (_, "match.capacity_exceeded") => "Kadroda bundan fazla kişi var; kişi sayısı bu kadar küçülemez.",
        (_, "match.invalid_capacity") => "Kişi sayısı 2 ile 30 arasında olmalı.",
        (_, "match.invalid_team_size") => "Takım 2 ile 11 kişi arasında olmalı.",
        (_, "match.mixed_capacity_odd") => "Karma maçta kişi sayısı çift olmalı.",
        (_, "match.invalid_external_count") => "Dışarıdan gelen sayısı geçersiz.",
        (_, "match.next_week_opened") => "Haftayanın maçı açıldı; tekrarı artık o maçtan açıp kapatabilirsin.",
        (_, "match.weekly_window_closed") => "Bu maç çok eski. Haftalık maç için yenisini aç.",
        (_, "match.not_started") => "Maç henüz başlamadı.",
        (_, "match.completion_window_closed") => "Tamamlama süresi (başlangıçtan 7 gün) geçti.",
        (_, "attendance.window_closed") => "Yoklama süresi (tamamlandıktan sonra 48 saat) geçti.",
        (_, "attendance.match_not_completed") => "Önce maçı tamamla.",
        (_, "rating.already_rated") => "Bu oyuncuya zaten puan verdin.",
        (_, "rating.window_closed") => "Puan verme süresi (tamamlandıktan sonra 7 gün) geçti.",
        (_, "rating.rater_not_present") => "Puan verebilmek için organizatörün seni “geldi” işaretlemesi gerekir.",
        (_, "rating.ratee_not_present") => "Bu oyuncu maça gelmedi olarak işaretli.",
        (_, "rating.not_participant") => "Bu maçın kadrosunda değilsin.",
        // Dilim 22: takım kuralı, özellikler ve maçın oyuncusu.
        (_, "rating.not_teammate") => "Yalnızca kendi takımındakileri puanlayabilirsin.",
        (_, "rating.invalid_attributes") => "Özellikler bu oyuncuya uymuyor. Sayfayı yenileyip tekrar dene.",
        (_, "mvp.already_voted") => "Bu maçta zaten oy verdin.",
        (_, "mvp.voting_closed") => "Maçın oyuncusu oylaması kapandı.",
        (_, "mvp.voter_not_present") => "Oy verebilmek için organizatörün seni “geldi” işaretlemesi gerekir.",
        (_, "mvp.candidate_not_present") => "Bu oyuncu maça gelmedi olarak işaretli.",
        (_, "mvp.self_vote") => "Kendine oy veremezsin.",
        (_, "match.not_organizer" or "request.not_responder" or "request.not_creator") => "Bunu yalnızca maçın organizatörü yapabilir.",
        _ => "Bir şeyler ters gitti. Tekrar dene.",
    };

    /// <summary>
    /// Organizatörün gözünden (Dilim 14): aynı kodun oyuncuya söylediği cümle ("Zaten kadrodasın") organizatöre yanlış olur.
    /// </summary>
    public static string ManageProblem(bool unreachable, ApiError? error) => error?.Code switch
    {
        _ when unreachable => Problem(unreachable, error),
        "match.already_participant" => "Bu oyuncu zaten kadroda.",
        "request.pending_exists" => "Bu oyuncunun bu maçla bekleyen bir isteği var (başvurusu ya da davetin).",
        "request.rejected_before" => "Bu oyuncunun başvurusunu daha önce reddettin.",
        "match.full" => "Maç dolu. Kabul etmek için önce yer açılmalı.",
        // Kadro düzeni ve kadrodan çıkarma (Dilim 16).
        "lineup.roster_changed" => "Sen düzenlerken kadro değişti. Saha yeniden yüklendi; düzeni bir daha kaydet.",
        "lineup.team_full" => "Bir takıma takım büyüklüğünden fazla oyuncu konamaz.",
        "lineup.invalid_formation" or "lineup.formation_required" => "Bu diziliş bu takım büyüklüğüne uymuyor.",
        "lineup.invalid_slot" or "lineup.slot_taken" or "lineup.opponent_half" => "Düzen kaydedilemedi: bir yer geçersiz. Sayfayı yenileyip tekrar dene.",
        "match.participant_not_found" => "Bu oyuncu artık kadroda değil.",
        "match.organizer_cannot_be_removed" => "Kendini kadrodan çıkaramazsın; maçı iptal edebilirsin.",
        "request.removed_before" => "Bu oyuncuyu kadrodan çıkarmıştın; yeniden başvuramaz, sen davet edebilirsin.",
        // Takım dengeleme (Dilim 18).
        "lineup.balance_mixed_only" => "Takım dengeleme yalnızca karma maçta yapılır.",
        "lineup.balance_too_few" => "Dengelemek için kadroda en az iki üye olmalı; +1'ler sayılmaz.",
        // Dışarıdan gelenler (Dilim 17).
        "guest.invalid_name" => "Getirdiğin kişilerden birinin adı geçersiz: 2–30 harf, rakam ve işaret olmaz.",
        "match.guest_not_found" => "Sen düzenlerken getirdiğin kişiler değişti. Sayfa yeniden yüklendi; bir daha kaydet.",
        _ => Problem(unreachable, error),
    };

    /// <summary>
    /// Dengeleme önerisinin açıklaması (Dilim 18, karar 18-6): takım düzeyinde, oyuncu başına güç yok. Takım 1 (A) önce.
    /// "Güç farkı %3 · Her takımda 1 kaleci · Hatlar 2-3-1 / 2-3-1".
    /// </summary>
    public static string BalanceSummary(BalancePreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        var keepers = preview.GoalkeepersA == preview.GoalkeepersB
            ? preview.GoalkeepersA == 0 ? "Kaleci yok" : $"Her takımda {preview.GoalkeepersA} kaleci"
            : $"Kaleciler {preview.GoalkeepersA} – {preview.GoalkeepersB}";
        var teams = preview.Roster.Lineup?.Teams ?? [];
        var lines = teams.Count == 2
            ? $" · Hatlar {teams.First(t => t.Team == Team.A).Formation} / {teams.First(t => t.Team == Team.B).Formation}"
            : "";
        return $"Güç farkı %{preview.DifferencePercent} · {keepers}{lines}";
    }

    /// <summary>Dilim 25: dengenin bir ölçütünün ekrandaki adı (sunucu adı değişirse olduğu gibi görünür).</summary>
    public static string CriterionName(string criterion) => criterion switch
    {
        "Strength" => "Güç dengesi",
        "PositionFit" => "Pozisyon uyumu",
        "LineMatchup" => "Hat eşleşmesi",
        "AttributeBalance" => "Özellik dengesi",
        "Variety" => "Çeşitlilik",
        _ => criterion,
    };

    /// <summary>Kaç kişi takım değiştiriyor (Dilim 18): sıfırsa takımlar zaten dengeli.</summary>
    public static string Moved(int moved) =>
        moved == 0 ? "Kimse takım değiştirmiyor: takımlar zaten dengeli." : $"{moved} kişi takım değiştiriyor.";

    public static string ManageProblem(ApiResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return ManageProblem(result.Unreachable, result.Error);
    }

    public static string ManageProblem<T>(ApiResult<T> result)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(result);
        return ManageProblem(result.Unreachable, result.Error);
    }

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
