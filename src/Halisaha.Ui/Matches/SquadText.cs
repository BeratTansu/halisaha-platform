using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Kalıcı takımın ve temponun Türkçesi (Karar 42), tek yerde.</summary>
public static class SquadText
{
    public static readonly IReadOnlyList<Tempo> Tempos = [Api.Tempo.Casual, Api.Tempo.Balanced, Api.Tempo.Competitive];

    /// <summary>"Topçu arıyoruz"da seçilen ve "Takım bul"da süzülen mevkiler.</summary>
    public static readonly IReadOnlyList<PositionChoice> Positions =
        [PositionChoice.Goalkeeper, PositionChoice.Defender, PositionChoice.Midfielder, PositionChoice.Forward];

    /// <summary>Takım kartında: "Kaleci arıyor", "Defans, forvet", "Her mevki".</summary>
    public static string Wanted(IReadOnlyList<PositionChoice> positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        return positions.Contains(PositionChoice.Any) ? "Her mevki" : positions.Count == 1 ? $"{List(positions)} arıyor" : List(positions);
    }

    /// <summary>Kaptanın ilanında: "Kaleci arıyorsunuz", "Defans ve forvet arıyorsunuz", "Her mevkiye topçu arıyorsunuz".</summary>
    public static string Seeking(IReadOnlyList<PositionChoice> positions)
    {
        ArgumentNullException.ThrowIfNull(positions);
        return positions.Contains(PositionChoice.Any) ? "Her mevkiye topçu arıyorsunuz" : $"{List(positions, " ve ")} arıyorsunuz";
    }

    /// <summary>"Kaleci, seviye 4"; seviye belli değilse ya da gizliyse yalnızca mevki.</summary>
    public static string Player(Forms.Position position, int? level) =>
        Forms.PositionNames.Of(position) + (level is { } known ? $", seviye {known}" : "");

    private static string List(IReadOnlyList<PositionChoice> positions, string last = ", ")
    {
        var names = positions.Select((p, i) => i == 0 ? AvailabilityText.Position(p) : AvailabilityText.Position(p).ToLowerInvariant()).ToList();
        return names.Count < 2 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + last + names[^1];
    }

    public static string Tempo(Tempo tempo) => tempo switch
    {
        Api.Tempo.Casual => "Keyfine",
        Api.Tempo.Balanced => "Dengeli",
        _ => "Rekabetçi",
    };

    public static string Role(SquadRole role) => role switch
    {
        SquadRole.Captain => "Kaptan",
        SquadRole.Deputy => "Yardımcı",
        _ => "Üye",
    };

    /// <summary>"Yurt Spor" → "YS", "Kartallar" → "KA": formanın üstündeki harfler.</summary>
    public static string Letters(string name)
    {
        var words = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var letters = words.Length > 1 ? $"{words[0][0]}{words[1][0]}" : words.Length == 1 ? words[0][..Math.Min(2, words[0].Length)] : "";
        // Kültür verisi olmadan Türkçe büyük harf (MatchText'teki gibi): i → İ, ı → I.
        return letters.Replace('i', 'İ').Replace('ı', 'I').ToUpperInvariant();
    }

    /// <summary>"Bucak, 14 üye, Rekabetçi".</summary>
    public static string Summary(string district, int members, Tempo? tempo) =>
        $"{district}, {members} üye" + (tempo is { } chosen ? $", {Tempo(chosen)}" : "");

    /// <summary>Üyeye maçın satırında: kadro, cevabı ya da sırada ne var.</summary>
    public static string MyStatus(SquadMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        return match switch
        {
            { OnRoster: true, IsAnnounced: true } => "Kadrodasın",
            { IsOrganizer: true } => "Senin maçın",
            { MyAnswer: false } => "Yokum dedin",
            { MyAnswer: true, IsAnnounced: true } => "Kadro doldu",
            { MyAnswer: true } => "Varım dedin",
            _ => "Var mısın?",
        };
    }

    public static string Of(ApiResult result) =>
        result.Unreachable ? MatchText.Problem(true, null) : Problem(result.Error?.Code) ?? MatchText.Problem(false, result.Error);

    public static string Of<T>(ApiResult<T> result)
        where T : class =>
        result.Unreachable ? MatchText.Problem(true, null) : Problem(result.Error?.Code) ?? MatchText.Problem(false, result.Error);

    /// <summary>Takım kodlarının karşılığı; bilinmeyen kod için null (çağıran genel metni seçer).</summary>
    public static string? Problem(string? code) => code switch
    {
        "squad.not_found" => "Bu takım bulunamadı ya da artık üyesi değilsin.",
        "squad.not_manager" => "Bunu yalnızca kaptan ya da yardımcıları yapabilir.",
        "squad.not_captain" => "Bunu yalnızca kaptan yapabilir.",
        "squad.member_not_found" => "Bu oyuncu artık takımda değil.",
        "squad.already_member" => "Bu oyuncu zaten takımda.",
        "squad.captain_cannot_leave" => "Kaptansın: önce kaptanlığı devret ya da takımı kapat.",
        "squad.full" => "Takım dolu (18 üye).",
        "squad.too_many_deputies" => "En fazla 2 yardımcı olabilir.",
        "squad.too_many_memberships" => "En fazla 10 takımda olunabilir.",
        "squad.too_many_captaincies" => "Bir oyuncu en fazla 3 takımın kaptanı olabilir.",
        "squad.has_upcoming_match" => "Takımın yaklaşan maçı var. Önce onu iptal et.",
        "squad.link_invalid" => "Bu davet bağlantısı artık geçerli değil. Kaptandan yenisini iste.",
        "squad.removed_before" => "Bu takımdan çıkarılmıştın. Dönmek için kaptanın sana özel davet göndermesi gerekir.",
        "squad.invitation_pending" => "Bu oyuncuya zaten davet gönderdin.",
        "squad.invitation_unavailable" => "Bu oyuncu şu an davet edilemiyor.",
        "squad.invitation_not_found" => "Bu davet artık geçerli değil.",
        "squad.match_too_close" => "Takımın bu saate iki saatten yakın başka bir maçı var.",
        "squad.invalid_name" => "Takım adı 3 ile 24 karakter arasında olmalı.",
        "squad.district_required" or "profile.district_not_found" => "Bir ilçe seç.",
        "match.not_squad_member" => "Bu maçta yalnızca takımın üyeleri cevap verebilir.",
        "match.player_not_coming" => "Seçtiklerinden biri artık gelemiyor. Liste yenilendi, tekrar seç.",
        "match.not_listed" => "Bu maç şu an başvuruya açık değil.",
        "match.successor_not_manager" => "Maç yalnızca kaptana ya da bir yardımcıya devredilebilir.",
        "match.organizer_cannot_withdraw" => "Bu maçın organizatörüsün. Gelemiyorsan maçı bir yöneticiye devret.",
        "match.full" => "Bu kadar kişiye yer yok.",
        "invitation.not_teammate" => "Bu oyuncuyu yalnızca oyuncu koduyla davet edebilirsin.",
        "squad.not_seeking_players" => "Bu takım artık topçu aramıyor.",
        "squad.application_pending" => "Bu takıma zaten başvurdun.",
        "squad.application_unavailable" => "Bu takıma şu an başvuramazsın.",
        "squad.application_not_found" => "Bu başvuru artık geçerli değil: geri alınmış, cevaplanmış ya da süresi dolmuş.",
        "squad.too_many_applications" => "Cevap bekleyen 5 başvurun var. Birini geri al ya da cevabını bekle.",
        "squad.invalid_positions" => "En az bir mevki seç.",
        "squad_report.already_open" => "Bu takımı zaten bildirdin; inceleniyor.",
        "squad_report.too_many" => "Bugün çok bildirim yaptın. Yarın yeniden dene.",
        "report.note_too_long" => "Not en fazla 280 karakter olabilir.",
        "squad_report.none_open" => "Bu takımın açık bildirimi kalmamış.",
        "profile.required" => "Bunun için oyuncu profilin olmalı.",
        _ => null,
    };
}
