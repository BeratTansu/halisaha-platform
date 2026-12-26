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
            // Karar 42: kalıcı takım. "Seçilmedin" ya da "yedeksin" denmez.
            NotificationType.SquadInvitationReceived => $"{actor} seni {notification.SquadName} takımına çağırdı",
            NotificationType.SquadInvitationAccepted => $"{actor} {notification.SquadName} davetini kabul etti",
            NotificationType.SquadMemberJoined => $"{actor} {notification.SquadName} takımına katıldı",
            NotificationType.SquadMemberLeft => $"{actor} {notification.SquadName} takımından ayrıldı",
            NotificationType.SquadMemberRemoved => $"{notification.SquadName} takımından çıkarıldın",
            NotificationType.SquadCaptaincyReceived => $"{notification.SquadName} takımının kaptanı artık sensin",
            NotificationType.SquadDeputyChosen => $"{notification.SquadName} takımında yardımcı kaptan oldun",
            NotificationType.SquadClosed => $"{notification.SquadName} takımı kapandı",
            NotificationType.SquadClosedByAdmin => $"{notification.SquadName} takımı kurallara uymadığı için kapatıldı",
            NotificationType.SquadNameReset => "Takımının adı uygunsuz bulundu ve sıfırlandı. Yeni bir ad ver",
            NotificationType.SquadMatchCall => $"{notification.SquadName ?? "Takımın"} maç yapıyor, var mısın?",
            NotificationType.SquadRosterChosen => "Kadrodasın",
            NotificationType.SquadRosterNotChosen => "Bu maç kadro doldu, yer açılırsa haber veririz",
            NotificationType.SquadRosterReminder => "Maç yaklaşıyor, kadroyu seçmedin",
            NotificationType.MatchHandedOver => "Takım maçının organizatörü artık sensin",
            // Karar 42, Paket 2: rakip teklifi ve bağlı maç.
            NotificationType.SquadOfferReceived => $"{notification.SquadName} takımına maç teklifi geldi",
            NotificationType.SquadOfferRejected => $"{notification.SquadName} takımının maç teklifi kabul edilmedi",
            NotificationType.SquadOfferClosed => $"{notification.SquadName} takımının teklif gönderdiği takım başkasıyla anlaştı",
            NotificationType.OpponentFound => $"{notification.SquadName} rakibini buldu",
            NotificationType.OpponentLost => "Rakip takım maçı iptal etti. Maçınız duruyor, yeniden rakip arıyor",
            NotificationType.VenueBooked => "Rakip takım sahayı tuttu",
            NotificationType.VenueBookingReminder => "Maça az kaldı, sahayı tuttunuz mu?",
            NotificationType.MatchChangeProposed => "Rakip takım saat ya da saha değişikliği öneriyor",
            NotificationType.MatchChangeRejected => "Rakip takım değişiklik önerinizi kabul etmedi",
            NotificationType.ScoreProposed => "Rakip takım skoru yazdı, doğru mu?",
            NotificationType.ScoreAgreed => "Maçın skoru kesinleşti",
            // Karar 42, Paket 3: takıma başvuru.
            NotificationType.SquadApplicationReceived => $"{actor} {notification.SquadName} takımına girmek istiyor",
            NotificationType.SquadApplicationAccepted => $"{notification.SquadName} takımına alındın",
            NotificationType.SquadApplicationRejected => $"{notification.SquadName} başvurunu kabul etmedi",
            _ => "Maçında bir gelişme var",
        };
    }

    /// <summary>Noktanın rengi, rozet ailesiyle aynı anlam: yeşil olumlu, mavi bilgi, kehribar dikkat, kırmızı olumsuz.</summary>
    public static string Tone(NotificationType type) => type switch
    {
        NotificationType.ApplicationAccepted or NotificationType.InvitationAccepted or NotificationType.MvpAwarded
            or NotificationType.FriendRequestAccepted or NotificationType.FriendLinkJoined or NotificationType.VenueSuggestionApproved
            or NotificationType.SquadInvitationAccepted or NotificationType.SquadMemberJoined or NotificationType.SquadCaptaincyReceived
            or NotificationType.SquadDeputyChosen or NotificationType.SquadRosterChosen
            or NotificationType.OpponentFound or NotificationType.VenueBooked or NotificationType.ScoreAgreed
            or NotificationType.SquadApplicationAccepted => "ok",
        NotificationType.ApplicationReceived or NotificationType.InvitationReceived or NotificationType.FriendRequestReceived
            or NotificationType.StatsRequested or NotificationType.StatsAwaitingApproval
            or NotificationType.WeeklyCall or NotificationType.WeeklyOpened or NotificationType.MatchReminder
            or NotificationType.SquadInvitationReceived or NotificationType.SquadMatchCall or NotificationType.SquadRosterNotChosen
            or NotificationType.MatchHandedOver or NotificationType.SquadOfferReceived or NotificationType.MatchChangeProposed
            or NotificationType.ScoreProposed or NotificationType.SquadApplicationReceived => "info",
        NotificationType.PlayerLeft or NotificationType.StatsCorrected or NotificationType.MatchChanged
            or NotificationType.WeeklyCallReminder or NotificationType.WeeklyStopped or NotificationType.WeeklyDeclined
            or NotificationType.SquadMemberLeft or NotificationType.SquadNameReset or NotificationType.SquadRosterReminder
            or NotificationType.VenueBookingReminder or NotificationType.OpponentLost or NotificationType.SquadOfferClosed
            or NotificationType.MatchChangeRejected or NotificationType.SquadApplicationRejected => "warn",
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
            NotificationType.SquadInvitationReceived or NotificationType.SquadMemberRemoved or NotificationType.SquadClosed
                or NotificationType.SquadClosedByAdmin => "/teams",
            NotificationType.SquadNameReset => $"/teams/{notification.SquadId}/edit",
            NotificationType.SquadInvitationAccepted or NotificationType.SquadMemberJoined or NotificationType.SquadMemberLeft
                or NotificationType.SquadCaptaincyReceived or NotificationType.SquadDeputyChosen or NotificationType.SquadApplicationAccepted => $"/teams/{notification.SquadId}",
            NotificationType.SquadRosterReminder => $"/matches/{notification.MatchId}/squad",
            NotificationType.SquadOfferReceived or NotificationType.SquadOfferRejected or NotificationType.SquadOfferClosed =>
                $"/teams/{notification.SquadId}/opponents",
            NotificationType.SquadApplicationReceived => $"/teams/{notification.SquadId}/applications",
            NotificationType.SquadApplicationRejected => "/search/teams",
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
