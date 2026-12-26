namespace Halisaha.Web.Legal;

/// <summary>
/// Aydınlatma metni ve kullanım koşullarının tek yerden değişen parçaları (Dilim 28). Köşeli parantezli değerler henüz belli değil:
/// uydurulmaz, sayfada yer tutucu olarak görünür. Canlıya gerçek kullanıcı almadan önce hepsi dolar ve
/// <see cref="IsDraft"/> kapanır (testi var: yer tutucu dururken kapanamaz).
/// </summary>
public static class LegalText
{
    /// <summary>Hukukçu onaylayana kadar doğru: iki sayfanın başında "taslak" uyarısı durur.</summary>
    public const bool IsDraft = true;

    public const string Version = "Taslak 13, 26 Aralık 2026";

    public const string Product = Brand.Name;
    public const string Website = "topculazim.com.tr";
    public const string Controller = "[VERİ SORUMLUSUNUN ADI VE ADRESİ]";
    public const string Contact = "[DESTEK E-POSTASI]";
    public const string HostingProvider = "[SUNUCU SAĞLAYICISI, ÜLKE]";
    public const string EmailProvider = "[E-POSTA SAĞLAYICISI, ÜLKE]";
    public const string BackupProvider = "[YEDEK SAĞLAYICISI, ÜLKE]";
    public const string ListingAiProvider = "Groq (ABD)";
    public const string PhoneAlertProvider = "Google Firebase (ABD)";

    public static readonly IReadOnlyList<string> ToBeDecided =
        [Controller, Contact, HostingProvider, EmailProvider, BackupProvider];

    // Süreler sunucudaki kuralların aynısı. Web o projelere referans vermez; eşitliği LegalTextTests (Api) denetler (sıfırlama bağlantısı hariç):
    // kuralın süresi değişirse metin sessizce yanlış kalmasın.
    public const int SessionDays = 30;
    public const int ResetLinkMinutes = 30;
    public const int NotificationDays = 30;
    public const int ReportDays = 180;
    public const int SuspensionDaysAfterLift = 365;
    public const int AvailabilityWeeks = 4;
    public const int FriendRequestDays = 30;
    public const int MatchChatDays = 30;
    public const int DirectMessageDays = 90;
    public const int VenueSuggestionDays = 180;
    public const int AdminActionDays = 365;
    public const int SquadInvitationDays = 30;
    public const int SquadAnswerDays = 30;
    public const int SquadApplicationDays = 14;
    public const int SquadApplicationRejectedDays = 30;
    public const int AfterSquadMatchDays = 14;
    public const int OpponentDays = 30;
    public const int PhoneHoursAfterStart = 3;
    public const int MinimumRatings = 3;
}
