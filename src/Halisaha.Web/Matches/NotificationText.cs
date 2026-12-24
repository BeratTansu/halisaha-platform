using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>
/// Bildirimlerin Türkçesi (Dilim 21, 21-9). Sunucu yalnızca türü ve adları verir (21-2 A2); cümle, renk, yaş ve gidilecek adres
/// burada, tek yerde.
/// </summary>
public static class NotificationText
{
    /// <summary>"Ahmet Y. başvurunu kabul etti". İptalde aktör yazılmaz: önemli olan maçın olmaması.</summary>
    public static string Sentence(Notification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var actor = notification.ActorName;
        return notification.Type switch
        {
            NotificationType.ApplicationReceived => $"{actor} maçına başvurdu",
            NotificationType.ApplicationAccepted => $"{actor} başvurunu kabul etti",
            NotificationType.ApplicationRejected => $"{actor} başvurunu reddetti",
            NotificationType.InvitationReceived => $"{actor} seni maçına davet etti",
            NotificationType.InvitationAccepted => $"{actor} davetini kabul etti",
            NotificationType.InvitationRejected => $"{actor} davetini reddetti",
            NotificationType.RemovedFromRoster => $"{actor} seni kadrodan çıkardı",
            NotificationType.PlayerLeft => $"{actor} maçından ayrıldı",
            NotificationType.MatchCancelled => "Maç iptal edildi",
            // Dilim 22: aktörü yok; oylar seçti.
            NotificationType.MvpAwarded => "Maçın oyuncusu seçildin",
            // Dilim 26: arkadaşlık olayları (maçsız).
            NotificationType.FriendRequestReceived => $"{actor} sana arkadaşlık isteği gönderdi",
            NotificationType.FriendRequestAccepted => $"{actor} arkadaşlık isteğini kabul etti",
            NotificationType.FriendLinkJoined => $"{actor} davet bağlantınla arkadaşın oldu",
            // Dilim 30: skor, gol ve asist.
            NotificationType.StatsRequested => "Maç bitti: golünü ve asistini yaz",
            NotificationType.StatsAwaitingApproval => "Onayını bekleyen gol ve asistler var",
            NotificationType.StatsCorrected => $"{actor} yazdığın gol ya da asisti düzeltti",
            // Dilim 35: haftalık maç ve hatırlatma.
            NotificationType.WeeklyCall => $"{actor} soruyor: bu hafta var mısın?",
            NotificationType.WeeklyCallReminder => $"{actor} hâlâ cevabını bekliyor: bu hafta var mısın?",
            NotificationType.WeeklyDeclined => $"{actor} bu hafta gelemiyor",
            NotificationType.WeeklyOpened => "Haftalık maçın açıldı, kadrona soruldu",
            NotificationType.WeeklyStopped => "Haftalık maçın durdu: saha artık listede yok",
            NotificationType.MatchReminder => "Maçın yaklaşıyor",
            NotificationType.MatchChanged => $"{actor} maçın bilgilerini değiştirdi",
            NotificationType.VenueSuggestionApproved => "Önerdiğin saha eklendi, artık orada maç açabilirsin",
            _ => "Maçında bir gelişme var",
        };
    }

    /// <summary>Noktanın rengi, rozet ailesiyle aynı anlam: yeşil olumlu, mavi bilgi, kehribar dikkat, kırmızı olumsuz.</summary>
    public static string Tone(NotificationType type) => type switch
    {
        NotificationType.ApplicationAccepted or NotificationType.InvitationAccepted or NotificationType.MvpAwarded
            or NotificationType.FriendRequestAccepted or NotificationType.FriendLinkJoined or NotificationType.VenueSuggestionApproved => "ok",
        NotificationType.ApplicationReceived or NotificationType.InvitationReceived or NotificationType.FriendRequestReceived
            or NotificationType.StatsRequested or NotificationType.StatsAwaitingApproval
            or NotificationType.WeeklyCall or NotificationType.WeeklyOpened or NotificationType.MatchReminder => "info",
        NotificationType.PlayerLeft or NotificationType.StatsCorrected or NotificationType.MatchChanged
            or NotificationType.WeeklyCallReminder or NotificationType.WeeklyStopped or NotificationType.WeeklyDeclined => "warn",
        _ => "bad",
    };

    /// <summary>
    /// Nereye gider: yeni başvuru cevap bekler, organizatörü Yönet'e götürür (Maçlarım'daki "senin hamlen" gibi); gerisi maç sayfası.
    /// </summary>
    public static string Href(Notification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        return notification.Type switch
        {
            NotificationType.ApplicationReceived or NotificationType.StatsAwaitingApproval or NotificationType.WeeklyOpened => $"/matches/{notification.MatchId}/manage",
            // Dilim 26: gelen istek cevap bekler (Arkadaşlar > İstekler); kabul ve bağlantı arkadaşın profiline.
            NotificationType.FriendRequestReceived => "/friends?tab=requests",
            NotificationType.FriendRequestAccepted or NotificationType.FriendLinkJoined => $"/friends/{notification.ActorId}",
            NotificationType.VenueSuggestionApproved => "/venues/suggest",
            _ => $"/matches/{notification.MatchId}",
        };
    }

    /// <summary>"az önce", "5 dk", "3 sa", "dün", "4 gün".</summary>
    public static string Age(DateTimeOffset createdAt, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var age = clock.GetUtcNow() - createdAt;
        return age switch
        {
            { TotalMinutes: < 1 } => "az önce",
            { TotalHours: < 1 } => $"{(int)age.TotalMinutes} dk",
            { TotalDays: < 1 } => $"{(int)age.TotalHours} sa",
            { TotalDays: < 2 } => "dün",
            _ => $"{(int)age.TotalDays} gün",
        };
    }

    /// <summary>Rozetteki sayı: 9'dan fazlası "9+".</summary>
    public static string Count(int unread) => unread > 9 ? "9+" : unread.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
