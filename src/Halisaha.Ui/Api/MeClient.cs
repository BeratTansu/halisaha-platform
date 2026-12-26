using System.Net.Http.Json;
using Halisaha.Web.Forms;
using Halisaha.Web.Session;

namespace Halisaha.Web.Api;

/// <summary>
/// <c>GET /api/me</c> cevabının arayüzün kullandığı kısmı. Admin'in oyuncu profili yoktur (Profile null). Telefon ve
/// "kadroma göster" (Dilim 14, G2) Profil sayfasında düzenlenir.
/// </summary>
public sealed record Me(
    Guid UserId, string Email, string FirstName, string LastName, string? PhoneNumber, bool ShowPhoneOnRoster, MeProfile? Profile,
    bool IsAdmin = false, bool HasPassword = true);

/// <summary>
/// <c>Side</c>, <c>SecondaryPosition</c>, <c>AssessmentPending</c> ("Profilini tamamla") ve <c>Attributes</c> Dilim 22'den.
/// Eski bir cevapta yoksa varsayılanları: bekliyor değil, özellik yok.
/// </summary>
public sealed record MeProfile(
    Position PreferredPosition,
    int SkillLevel,
    LocationOption District,
    LocationOption Province,
    string PlayerCode,
    PlayingSide Side = PlayingSide.Any,
    Position? SecondaryPosition = null,
    bool AssessmentPending = false,
    IReadOnlyList<AttributeScore>? Attributes = null,
    MatchRecord? MatchRecord = null,
    bool ShowProfileToFriends = true,
    Jersey? Jersey = null,
    bool ReadReceipts = true,
    bool NeedsPosition = false);

/// <summary>Dilim 22: "geldi" olduğun tamamlanmış maçlar, MVP sayısı ve kadroda gösterme tercihi.</summary>
public sealed record MatchRecord(bool ShowOnRoster, int Matches, int Mvps);

/// <summary>Bir özellik (1–5) ve birinci hattaki ağırlığı.</summary>
public sealed record AttributeScore(PlayerAttribute Attribute, int Value, decimal Weight);

/// <summary>Seviyenin hesabı: ağırlıklı ortalama ve iki deneyim düzeltmesi.</summary>
public sealed record AssessmentCalculation(decimal WeightedAverage, decimal FrequencyAdjustment, decimal TeamHistoryAdjustment);

/// <summary>
/// <c>GET/PUT /api/me/assessment</c> (Dilim 22). <c>IsPending</c>: bir cevap eksik; o zaman <c>Calculation</c> yok, özellikler
/// geçici.
/// </summary>
public sealed record Assessment(
    Position PreferredPosition,
    PlayingSide Side,
    Position? SecondaryPosition,
    int SkillLevel,
    bool IsPending,
    Dictionary<AssessmentQuestion, int>? Answers,
    IReadOnlyList<AttributeScore> Attributes,
    AssessmentCalculation? Calculation);

/// <summary>Maçlarım satırının türü: açtığım, kadrosunda olduğum, cevap vermeden kaçırdığım davet (yalnızca geçmişte).</summary>
public enum MyMatchKind { Organizer = 1, Player = 2, MissedInvitation = 3 }

public enum Attendance { NotRecorded = 0, Present = 1, Absent = 2 }

/// <summary>Maçlarım, davetlerim ve başvurularım listelerindeki maç özeti (hepsi aynı şekil).</summary>
public sealed record MyMatchSummary(
    Guid Id, DateTimeOffset StartsAt, string VenueName, string DistrictName, string Organizer, MatchState State, int MissingPlayers,
    SquadBadge? Squad = null);

/// <summary><see cref="PendingApplications"/> (Dilim 14): organizatörsem maçıma gelen, cevabımı bekleyen başvurular.</summary>
public sealed record MyMatchItem(MyMatchKind Kind, MyMatchSummary Match, Attendance? MyAttendance, int PendingApplications = 0);

public sealed record MyMatchesPage(IReadOnlyList<MyMatchItem> Items, int Page, int PageSize, bool HasMore);

public sealed record MyInvitation(Guid InvitationId, MyMatchSummary Match, DateTimeOffset InvitedAt, bool IsWeekly = false);

public sealed record MyApplication(Guid ApplicationId, MyMatchSummary Match, DateTimeOffset AppliedAt);

/// <summary>Birlikte "geldi" olduğum oyuncular (Dilim 10), en son oynanan üstte; Yönet ekranında davet için.</summary>
public sealed record Teammate(Guid PlayerId, string DisplayName, Position Position, int MatchesTogether, DateTimeOffset LastPlayedAt);

/// <summary>Hesap silme önizlemesindeki maç (Dilim 17): ne zaman, nerede, organizatör dışında kadroda kaç kişi.</summary>
public sealed record DeletionMatch(Guid MatchId, DateTimeOffset StartsAt, string VenueName, int OthersOnRoster);

/// <summary><c>GET /api/me/deletion-preview</c>: silinirse hemen olacaklar ve adsız kalacak geçmiş. Sunucu hesaplar.</summary>
public sealed record DeletionPreview(
    IReadOnlyList<DeletionMatch> CancelledMatches,
    IReadOnlyList<DeletionMatch> LeftMatches,
    int WithdrawnApplications,
    int DeclinedInvitations,
    int PlayedMatches,
    IReadOnlyList<DeletionMatch>? HandedOverMatches = null,
    IReadOnlyList<string>? CaptainOf = null);

/// <param name="vault">Telefonda refresh token'ın yeri; tarayıcıda yok.</param>
public sealed class MeClient(HttpClient http, IRefreshTokenVault? vault = null)
{
    /// <summary>Profil; API'ye ulaşılamaz ya da reddederse null (oturum düştüyse SessionWatcher girişe götürür).</summary>
    public async Task<Me?> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("api/me", cancellationToken);
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<Me>(ApiJson.Options, cancellationToken)
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    /// <summary><c>GET /api/me/matches?when=upcoming|past</c>, sayfalı (Dilim 10).</summary>
    public Task<ApiResult<MyMatchesPage>> MatchesAsync(bool past, int page, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MyMatchesPage>(
            ct => http.GetAsync($"api/me/matches?when={(past ? "past" : "upcoming")}&page={page}", ct), cancellationToken);

    /// <summary>Cevabımı bekleyen davetler: bekleyen, maçı başlamamış.</summary>
    public Task<ApiResult<List<MyInvitation>>> InvitationsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<MyInvitation>>(ct => http.GetAsync("api/me/invitations", ct), cancellationToken);

    /// <summary><c>PUT /api/me/phone</c>: boş numara siler. Sonra <c>GET /api/me</c> yeniden okunur.</summary>
    public Task<ApiResult> UpdatePhoneAsync(string? phoneNumber, bool showOnRoster, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync("api/me/phone", new { phoneNumber, showOnRoster }, ApiJson.Options, ct), cancellationToken);

    /// <summary><c>GET /api/me/assessment</c> (Dilim 22): profil soruların ve seviyenin hesabı.</summary>
    public Task<ApiResult<Assessment>> AssessmentAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<Assessment>(ct => http.GetAsync("api/me/assessment", ct), cancellationToken);

    /// <summary><c>PUT /api/me/assessment</c> (Dilim 22): bütün cevaplar birlikte; cevap hesabın kendisi (sonuç ekranı).</summary>
    public Task<ApiResult<Assessment>> SubmitAssessmentAsync(AssessmentForm form, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        return ApiCall.ReadAsync<Assessment>(
            ct => http.PutAsJsonAsync("api/me/assessment", form.ToRequest(), ApiJson.Options, ct), cancellationToken);
    }

    /// <summary><c>PUT /api/me/profile</c> (Dilim 17): ad, soyad, pozisyon, seviye, ilçe. Sonra <c>GET /api/me</c> yeniden okunur.</summary>
    public Task<ApiResult> UpdateProfileAsync(ProfileForm form, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        return ApiCall.SendAsync(ct => http.PutAsJsonAsync("api/me/profile", form.ToRequest(), ApiJson.Options, ct), cancellationToken);
    }

    /// <summary><c>PUT /api/me/jersey</c> (Dilim 29): forma rengi ve numarası; <c>null</c> formayı kaldırır.</summary>
    public Task<ApiResult> ChooseJerseyAsync(Jersey? jersey, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            ct => http.PutAsJsonAsync("api/me/jersey", new { color = jersey?.Color, number = jersey?.Number }, ApiJson.Options, ct), cancellationToken);

    /// <summary>Dilim 37: kısa kayıtta sorulmayan pozisyon.</summary>
    public Task<ApiResult> ChoosePositionAsync(Position position, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync("api/me/position", new { position }, ApiJson.Options, ct), cancellationToken);

    /// <summary>
    /// <c>POST /api/auth/password</c> (Dilim 17). Adres /api/auth: tarayıcı bu cihazın oturum çerezini gönderir, sunucu bu
    /// oturumu açık bırakıp diğerlerini kapatır. Telefonda aynı işi gövdedeki token görür.
    /// </summary>
    public Task<ApiResult> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            async ct => await http.PostAsJsonAsync(
                AuthRoutes.Of("password", vault),
                vault is null
                    ? new { currentPassword, newPassword }
                    : (object)new { currentPassword, newPassword, refreshToken = await vault.ReadAsync() },
                ApiJson.Options, ct),
            cancellationToken);

    public Task<ApiResult<DeletionPreview>> DeletionPreviewAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<DeletionPreview>(ct => http.GetAsync("api/me/deletion-preview", ct), cancellationToken);

    /// <summary><c>POST /api/me/deletion</c> (Dilim 17): parolayla hesap silme. Başarıda sunucu oturum çerezini siler.</summary>
    /// <param name="email">Parolası olmayan (Google) hesapta parola yerine.</param>
    public Task<ApiResult> DeleteAccountAsync(string? password, string? email = null, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync("api/me/deletion", password is null ? new { email } : (object)new { password }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<List<Teammate>>> TeammatesAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<Teammate>>(ct => http.GetAsync("api/me/teammates", ct), cancellationToken);

    /// <summary>Organizatörün cevabını bekleyen başvurularım.</summary>
    public Task<ApiResult<List<MyApplication>>> ApplicationsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<MyApplication>>(ct => http.GetAsync("api/me/applications", ct), cancellationToken);
}
