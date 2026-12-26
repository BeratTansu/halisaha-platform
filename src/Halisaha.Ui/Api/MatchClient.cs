using System.Globalization;
using System.Net.Http.Json;
using Halisaha.Web.Forms;
using Halisaha.Web.Session;

namespace Halisaha.Web.Api;

/// <summary>Arama kartı: <c>POST /api/matches/search</c> cevabının bir elemanı.</summary>
public sealed record MatchSummary(
    Guid Id,
    MatchType Type,
    DateTimeOffset StartsAt,
    int Capacity,
    int TeamSize,
    int MissingPlayers,
    MatchVenueSummary Venue,
    double? DistanceKm,
    ViewerRelation? MyStatus,
    FriendsInMatch? Friends = null,
    int? PricePerPlayer = null,
    Tempo? Tempo = null,
    SquadBadge? Squad = null);

/// <summary>Dilim 26 (V5 A): kadrodaki ilk arkadaşın "Ad S." adı ve kaç arkadaşın var.</summary>
public sealed record FriendsInMatch(string FirstName, int Count);

public sealed record MatchVenueSummary(int Id, string Name, string District);

/// <summary>Dilim 34: <see cref="Days"/> ve <see cref="Nearby"/> yalnızca ilk sayfada gelir.</summary>
public sealed record MatchSearchPage(
    IReadOnlyList<MatchSummary> Items, int Page, int PageSize, bool HasMore,
    IReadOnlyList<MatchDayCount>? Days = null, NearbyMatches? Nearby = null);

/// <summary>Bir günün (Türkiye saatiyle) katılınabilir maç sayısı ve toplam eksik oyuncusu.</summary>
public sealed record MatchDayCount(DateOnly Date, int Matches, int MissingPlayers);

/// <summary>İlçede az maç varken çevredekiler; <see cref="Scope"/> başlığı seçer.</summary>
public sealed record NearbyMatches(NearbyScope Scope, IReadOnlyList<MatchSummary> Items);

public enum NearbyScope
{
    /// <summary>Yakın ilçeler.</summary>
    Near = 1,

    /// <summary>İlçede saha yok: ilin öteki ilçeleri.</summary>
    Province = 2,
}

/// <summary>"Sana uygun" (Dilim 20): arama satırının aynısı ve en fazla iki gerekçe. Puan gelmez.</summary>
/// <summary>
/// Dilim 27: havuzdan biri, organizatörün gördüğü kadarıyla: kısa ad, seçtiği pozisyonlar, "Önerilen" mi, "X lazım" gerekçeleri.
/// Günler ve ilçeler gelmez.
/// </summary>
public sealed record PoolSuggestion(
    Guid PlayerId, string DisplayName, IReadOnlyList<PositionChoice> Positions, bool Recommended, IReadOnlyList<FitReason>? Reasons);

public sealed record MatchSuggestion(MatchSummary Match, IReadOnlyList<FitReason>? Reasons);

/// <summary>
/// Davet önerisi (Dilim 20): birlikte oynadıklarım satırı ve organizatöre gösterilebilen gerekçe. Sırayı sunucu verir.
/// </summary>
public sealed record InviteSuggestion(
    Guid PlayerId, string DisplayName, Position Position, int MatchesTogether, DateTimeOffset LastPlayedAt, IReadOnlyList<FitReason>? Reasons);

/// <summary>
/// Nerede aranacağı: konum ya da ilçe ya da hiçbiri (sunucu profil ilçesine bakar). Konum yalnızca istek gövdesinde
/// gider, adrese yazılmaz (Karar 12: URL'ler loglara ve tarayıcı geçmişine düşer).
/// </summary>
public sealed record SearchArea(double? Latitude = null, double? Longitude = null, int? DistrictId = null)
{
    public static SearchArea ProfileDistrict { get; } = new();

    public static SearchArea Near(double latitude, double longitude) => new(latitude, longitude);

    public static SearchArea District(int districtId) => new(DistrictId: districtId);
}

/// <summary><c>GET /api/matches/{id}</c>: maçın kendisi herkese aynı, <see cref="Viewer"/> isteyene özel.</summary>
public sealed record MatchDetail(
    Guid Id,
    MatchType Type,
    MatchState State,
    DateTimeOffset StartsAt,
    int Capacity,
    int TeamSize,
    int MissingPlayers,
    string? Description,
    MatchOrganizer Organizer,
    MatchVenue Venue,
    MatchViewer Viewer,
    MatchMvp? Mvp = null,
    int? PricePerPlayer = null,
    MatchWeekly? Weekly = null,
    Tempo? Tempo = null,
    MatchSquad? Squad = null);

/// <summary>
/// Haftalık maç (Dilim 35). <see cref="HeldSpots"/>: cevabı beklenen eski kadro için tutulan yer, eksik sayısının içinde.
/// <see cref="AskedMe"/>: bana "bu hafta var mısın?" soruldu.
/// </summary>
public sealed record MatchWeekly(bool Repeats, bool NextOpened, int HeldSpots, bool AskedMe);

/// <summary>Dilim 22: açıklanmış maçın oyuncusu; <see cref="Winners"/> boşsa oy yetmedi. Oy sayısı gelmez.</summary>
public sealed record MatchMvp(IReadOnlyList<MvpWinner> Winners);

/// <summary>Kazanan: üyenin "Ad S."i ya da +1'in adı (adsız +1'de null; organizatörün adıyla yazılır).</summary>
public sealed record MvpWinner(string? DisplayName, bool IsGuest);

public sealed record MatchOrganizer(string DisplayName);

/// <summary>Dilim 36: yol tarifi için koordinat, işletmenin yayımladığı telefon ve özellikler.</summary>
public sealed record MatchVenue(
    int Id, string Name, string Address, LocationOption District, LocationOption Province, double Latitude = 0, double Longitude = 0,
    string? Phone = null, VenueFeatures? Features = null);

/// <summary>İsteyenin ilişkisi ve basabileceği düğmeler; <see cref="RequestId"/> yalnızca bekleyen istek varken.</summary>
public sealed record MatchViewer(ViewerRelation Relation, Guid? RequestId, IReadOnlyList<ViewerAction> Actions);

/// <summary>
/// <c>GET /api/matches/{id}/roster</c>: herkes "Ad S."; <see cref="RosterPlayer.IsMe"/> yalnızca benim satırım.
/// <see cref="Lineup"/> (Dilim 15): sahadaki dizilişi sunucu hesaplar; gelmezse sayfa yalnızca listeyi gösterir.
/// <see cref="PlayedLineup"/> (Dilim 22): doluysa maç tamamlanmış ve <see cref="Lineup"/> oynanan kadro.
/// </summary>
public sealed record MatchRoster(
    IReadOnlyList<RosterPlayer> Players, int ExternalPlayerCount, Lineup? Lineup = null, IReadOnlyList<RosterGuest>? Guests = null,
    PlayedLineupSource? PlayedLineup = null)
{
    /// <summary>+1'ler (Dilim 17); eski cevapta liste yoksa sayı kadar adsız +1.</summary>
    public IReadOnlyList<RosterGuest> GuestList =>
        Guests ?? [.. Enumerable.Range(0, ExternalPlayerCount).Select(_ => new RosterGuest(Guid.Empty, null, null))];
}

/// <summary>Kadrodaki +1 (Dilim 17): organizatörün verdiği kısa ad ("Eren E.", yoksa null) ve pozisyonu.</summary>
public sealed record RosterGuest(Guid Id, string? DisplayName, Position? Position)
{
    public string Label => DisplayName ?? "+1";
}

/// <summary>
/// Kadronun sahadaki hâli: karma maçta iki takım (A altta, B üstte), rakipli maçta yalnızca A ve üst yarı rakibin.
/// <see cref="IsManual"/> (Dilim 16): organizatör düzenledi. <see cref="Formations"/>: bu takım büyüklüğünde seçilebilecek dizilişler.
/// </summary>
public sealed record Lineup(bool HasOpponent, IReadOnlyList<TeamLineup> Teams, bool IsManual = false, IReadOnlyList<string>? Formations = null);

public sealed record TeamLineup(Team Team, string Formation, IReadOnlyList<LineupSlot> Slots);

/// <summary>Bir yer: <see cref="Player"/> kadro listesindeki sıra; <see cref="External"/> dışarıdan gelen; ikisi de yoksa boş.</summary>
public sealed record LineupSlot(Position Line, int? Player, bool External, int? Guest = null);

/// <summary>
/// <see cref="Phone"/> (Dilim 14, G2): yalnızca sunucu izin verince dolu; çoğu zaman null. <see cref="PlayerId"/> (Dilim 16):
/// yalnızca organizatöre dolu (düzeni kaydetmek ve kadrodan çıkarmak için).
/// </summary>
public sealed record RosterPlayer(
    string DisplayName, Position Position, bool IsOrganizer, bool IsMe, string? Phone = null, Guid? PlayerId = null, RosterRecord? Record = null)
{
    /// <summary>Dilim 26 Parti 2 (kadro kartı): yalnızca sen de kadrodaysan ve satır senin değilse; kart bununla açılır.</summary>
    public Guid? ParticipationId { get; init; }

    /// <summary>Kart: arkadaşınsa Id'si ("Profilini gör").</summary>
    public Guid? FriendId { get; init; }

    /// <summary>Kart: bu kişiye bekleyen isteğin var.</summary>
    public bool FriendRequestSent { get; init; }

    /// <summary>Dilim 29: forması; seçmediyse null.</summary>
    public Jersey? Jersey { get; init; }
}

/// <summary>Dilim 22: "12 maç · 3 kez MVP", yalnızca oyuncu kadroda göstermeyi seçtiyse gelir.</summary>
public sealed record RosterRecord(int Matches, int Mvps);

/// <summary>Kaydedilecek düzende bir oyuncunun yeri (Dilim 16): takım, hat, hattaki sıra (soldan, 0'dan).</summary>
public sealed record LineupPlacement(Guid PlayerId, Team Team, Position Line, int Order);

/// <summary>Dilim 17: bir +1'in organizatörün koyduğu yeri ("+1" kararı A).</summary>
public sealed record GuestPlacement(Guid GuestId, Team Team, Position Line, int Order);

/// <summary>Dilim 18: organizatörün bir +1 için tahmini (1–5); yalnızca dengeleme isteğinde gider, kaydedilmez.</summary>
public sealed record GuestLevel(Guid GuestId, int Level);

/// <summary>
/// Dilim 18: dengeleme önerisi. <see cref="Roster"/> önerinin kadrosu, <c>Lineup</c>'ı önerilen saha (yerler bu kadronun sırasını
/// taşır). Açıklama takım düzeyinde: güç farkı yüzdesi, takım başına kaleci, takım değiştiren kişi sayısı. Dilim 25:
/// <see cref="Balance"/> dengenin puanı ve beş ölçüt.
/// </summary>
public sealed record BalancePreview(MatchRoster Roster, int DifferencePercent, int GoalkeepersA, int GoalkeepersB, int Moved, BalanceScore? Balance = null);

/// <summary>Dilim 25 (karar 25-2 A): dengenin puanı (0–100) ve ölçütleri önem sırasıyla.</summary>
public sealed record BalanceScore(int Total, IReadOnlyList<CriterionScore> Criteria);

/// <summary>Bir ölçüt: adı (<c>Strength</c>, <c>PositionFit</c>, <c>LineMatchup</c>, <c>AttributeBalance</c>, <c>Variety</c>), ağırlığı ve puanı.</summary>
public sealed record CriterionScore(string Criterion, int Weight, int Score);

/// <summary>Paylaşılan maçın girişsiz hâli (Dilim 37): kişi bilgisi yok.</summary>
public sealed record PublicMatch(
    MatchType Type, MatchState State, DateTimeOffset StartsAt, int Capacity, int TeamSize, int MissingPlayers, int? PricePerPlayer, PublicVenue Venue);

public sealed record PublicVenue(
    string Name, string Address, string District, string Province, double Latitude, double Longitude, VenueFeatures? Features = null);

/// <summary>Maç aç formundaki saha: <c>GET /api/venues?districtId=</c> elemanının kullanılan kısmı (yalnızca aktifler gelir).</summary>
public sealed record VenueOption(int Id, string Name, string Address, VenueFeatures? Features = null);

public sealed record MatchCreated(Guid Id);

/// <summary>
/// Yönet ekranı (Dilim 14): <c>GET /api/matches/{id}/requests</c> elemanı. Başvuru ve organizatörün kendi gönderdiği bekleyen
/// davet aynı listede; <see cref="Type"/> hangisi olduğunu söyler. Oyuncunun Id'si yok: istek kendi Id'siyle yönetilir.
/// </summary>
public sealed record PendingRequest(Guid Id, RequestType Type, Applicant Player, DateTimeOffset AppliedAt);

public sealed record Applicant(string DisplayName, Position Position, int SkillLevel, PlayerRating? Rating, PlayerReliability? Reliability);

public sealed record PlayerRating(double Average, int Count);

/// <summary>"Son <see cref="Total"/> maçın <see cref="Present"/> tanesine geldi."</summary>
public sealed record PlayerReliability(int Present, int Total);

/// <summary><c>GET /api/players/by-code/{code}</c>: davet etmeden önce kimi davet ettiğini görmek için.</summary>
public sealed record PlayerLookup(Guid PlayerId, string DisplayName, Position Position);

/// <summary>
/// <c>GET /api/matches/{id}/attendance</c>: organizatör bütün kadroyu görür (G3). <see cref="EditableUntil"/> tamamlanmamış
/// maçta null.
/// </summary>
public sealed record AttendanceSheet(DateTimeOffset? EditableUntil, IReadOnlyList<AttendanceRow> Players);

/// <summary>
/// <c>GET /api/matches/{id}/ratings/mine</c> (Dilim 9): kime verebilirim, kime kaç verdim (yalnızca kendi verdiğim, G4).
/// Puanlayan "geldi" değilse liste boş ve <see cref="CanRate"/> false. Dilim 22: liste yalnızca kendi takımın, "az puan alan"
/// sırasıyla; <see cref="Mvp"/> maçın oyuncusu oylaması.
/// </summary>
public sealed record RatingSheet(bool CanRate, DateTimeOffset? RatableUntil, IReadOnlyList<RateablePlayer> Players, MvpSheet? Mvp = null);

/// <summary>
/// Dilim 22: bu maçtaki rolü (<see cref="PlayedLine"/>, <see cref="PlayedSide"/>; eski maçta null) ve puanlanacak özellikler
/// (kaleciye yalnızca Kalecilik; eski maçta boş: yalnızca genel puan).
/// </summary>
public sealed record RateablePlayer(
    Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, int? MyScore,
    Position? PlayedLine = null, Forms.PlayingSide? PlayedSide = null, int? PlayedOrder = null, IReadOnlyList<Forms.PlayerAttribute>? Attributes = null);

/// <summary>Bir özelliğe verilen değer (Dilim 22) ve genel puandan değiştirilip değiştirilmediği.</summary>
public sealed record AttributeRating(Forms.PlayerAttribute Attribute, int Value, bool Changed);

/// <summary>
/// Maçın oyuncusu oylaması (Dilim 22, N22-8). Adaylar iki takımdan (sen hariç) ve +1'ler; adsız +1'in adı yok,
/// <see cref="OrganizerName"/> ile yazılır. Yalnızca kendi oyun görünür.
/// </summary>
public sealed record MvpSheet(bool CanVote, DateTimeOffset? VotableUntil, MvpChoice? MyVote, string OrganizerName, IReadOnlyList<MvpCandidate> Candidates,
    DateTimeOffset? OpensAt = null);

/// <summary>Bir aday: üye (<see cref="PlayerId"/>) ya da +1 (<see cref="GuestId"/>).</summary>
/// <param name="OpponentName">Rakip takımın adayıysa takımının adı (Karar 42-7).</param>
public sealed record MvpCandidate(Guid? PlayerId, Guid? GuestId, string? DisplayName, string? OpponentName = null)
{
    public bool Is(MvpChoice? choice) => choice is { } c && c.PlayerId == PlayerId && c.GuestId == GuestId;
}

public sealed record MvpChoice(Guid? PlayerId, Guid? GuestId);

public sealed record AttendanceRow(Guid PlayerId, string DisplayName, Position Position, bool IsOrganizer, Attendance Attendance);

/// <summary>Maç çağrıları (Dilim 13). Hepsi <see cref="ApiCall"/> kalıbıyla: değer, kodlu red ya da ulaşılamadı.</summary>
public sealed class MatchClient(HttpClient http, AccessTokenStore tokens)
{
    /// <summary>
    /// Yalnızca verilen alanlar gönderilir; boş gövde "profil ilçem" demektir. Yarıçap gönderilmez: sunucunun
    /// varsayılanı (10 km) kullanılır. Misafir ayrı uca gider: rozet, arkadaş ve takım adı gelmez, bölgeyi kendi vermeli.
    /// </summary>
    public Task<ApiResult<MatchSearchPage>> SearchAsync(
        SearchArea area, int page, DateOnly? day = null, Tempo? tempo = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(area);
        var body = new Dictionary<string, object> { ["page"] = page };
        if (area is { Latitude: { } latitude, Longitude: { } longitude })
        {
            body["latitude"] = latitude;
            body["longitude"] = longitude;
        }
        else if (area.DistrictId is { } districtId)
        {
            body["districtId"] = districtId;
        }

        if (tempo is { } chosen)
        {
            body["tempo"] = chosen;
        }

        if (day is { } date)
        {
            body["day"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        var address = tokens.IsSignedIn ? "api/matches/search" : "api/public/matches/search";
        return ApiCall.ReadAsync<MatchSearchPage>(ct => http.PostAsJsonAsync(address, body, ApiJson.Options, ct), cancellationToken);
    }

    public Task<ApiResult<MatchDetail>> GetAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchDetail>(ct => http.GetAsync($"api/matches/{matchId}", ct), cancellationToken);

    public Task<ApiResult<MatchRoster>> GetRosterAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchRoster>(ct => http.GetAsync($"api/matches/{matchId}/roster", ct), cancellationToken);

    /// <summary>
    /// Detaydaki bir düğmenin isteği. Hangi düğmenin çıkacağını sunucu söyler (viewer.actions); burada yalnızca her
    /// düğmenin hangi adrese gittiği var, kural yok.
    /// </summary>
    /// <param name="source">Dilim 20: yalnızca başvuruda, sayfaya nereden gelindiği (ölçüm).</param>
    public Task<ApiResult> PerformAsync(
        Guid matchId, ViewerAction action, Guid? requestId, CancellationToken cancellationToken = default, RequestSource? source = null)
    {
        var url = action switch
        {
            ViewerAction.Apply => source is { } from
                ? $"api/matches/{matchId}/applications?source={from}"
                : $"api/matches/{matchId}/applications",
            ViewerAction.Leave => $"api/matches/{matchId}/leave",
            ViewerAction.Withdraw => $"api/matches/{matchId}/requests/{Required(requestId)}/withdraw",
            ViewerAction.AcceptInvitation => $"api/matches/{matchId}/requests/{Required(requestId)}/accept",
            ViewerAction.DeclineInvitation => $"api/matches/{matchId}/requests/{Required(requestId)}/reject",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action."),
        };

        return ApiCall.SendAsync(ct => http.PostAsync(url, content: null, ct), cancellationToken);
    }

    /// <summary>Bir ilçenin aktif sahaları, ada göre (karar 4A).</summary>
    /// <summary>Dilim 37: girişsiz maç sayfası.</summary>
    public Task<ApiResult<PublicMatch>> GetPublicAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<PublicMatch>(ct => http.GetAsync($"api/public/matches/{matchId}", ct), cancellationToken);

    /// <summary>Dilim 38: maçı düzenle.</summary>
    public Task<ApiResult> EditAsync(Guid matchId, object body, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<List<VenueOption>>> VenuesAsync(int districtId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<VenueOption>>(ct => http.GetAsync($"api/venues?districtId={districtId}", ct), cancellationToken);

    /// <summary><c>POST /api/matches</c>: 201 + yeni maçın Id'si.</summary>
    public Task<ApiResult<MatchCreated>> CreateAsync(object request, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchCreated>(ct => http.PostAsJsonAsync("api/matches", request, ApiJson.Options, ct), cancellationToken);

    /// <summary>İlanı çöz (Dilim 19): formun önerisi. Sunucu hiçbir şey yazmaz; 503 <c>ai.unavailable</c> = form elle doldurulur.</summary>
    public Task<ApiResult<ListingSuggestion>> ParseListingAsync(string text, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<ListingSuggestion>(ct => http.PostAsJsonAsync("api/matches/parse-listing", new { text }, ApiJson.Options, ct), cancellationToken);

    // ---- Yönet ekranı (Dilim 14) ----

    public Task<ApiResult<List<PendingRequest>>> PendingRequestsAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<PendingRequest>>(ct => http.GetAsync($"api/matches/{matchId}/requests", ct), cancellationToken);

    /// <summary>Başvuruyu kabul/ret ya da gönderdiğin daveti geri al. Hangi isteğe ne yapılabileceğini sunucu söyler.</summary>
    public Task<ApiResult> RespondAsync(Guid matchId, Guid requestId, RequestResponse response, CancellationToken cancellationToken = default)
    {
        var verb = response switch
        {
            RequestResponse.Accept => "accept",
            RequestResponse.Reject => "reject",
            RequestResponse.Withdraw => "withdraw",
            _ => throw new ArgumentOutOfRangeException(nameof(response), response, "Unknown response."),
        };

        return ApiCall.SendAsync(ct => http.PostAsync($"api/matches/{matchId}/requests/{requestId}/{verb}", content: null, ct), cancellationToken);
    }

    /// <summary>Kod adreste gider: kaçışlanır (kullanıcı ne yazarsa yazsın adresin yapısı değişmez).</summary>
    public Task<ApiResult<PlayerLookup>> FindPlayerAsync(string code, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<PlayerLookup>(ct => http.GetAsync($"api/players/by-code/{Uri.EscapeDataString(code)}", ct), cancellationToken);

    /// <summary>Oyuncu koduyla davet: herkese (kodu bilen davet eder).</summary>
    public Task<ApiResult> InviteByCodeAsync(Guid matchId, string code, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync($"api/matches/{matchId}/invitations", new { playerCode = code }, ApiJson.Options, ct), cancellationToken);

    /// <summary>Bu maça davet edilebilecek birlikte oynadıkların, uygun olan üstte (Dilim 20). Yalnızca organizatör.</summary>
    public Task<ApiResult<List<InviteSuggestion>>> InviteSuggestionsAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<InviteSuggestion>>(ct => http.GetAsync($"api/matches/{matchId}/invite-suggestions", ct), cancellationToken);

    /// <summary>Dilim 26 (A5, V3): "Arkadaşlarım" sekmesi; aynı sıra, aday havuzu arkadaşlar.</summary>
    public Task<ApiResult<List<InviteSuggestion>>> FriendInviteSuggestionsAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<InviteSuggestion>>(ct => http.GetAsync($"api/matches/{matchId}/invite-suggestions?pool=Friends", ct), cancellationToken);

    /// <summary>Dilim 27 (V2 A): "Müsait" sekmesi; önce "Önerilen"ler, sonra uyum sırası. Yalnızca organizatör.</summary>
    public Task<ApiResult<List<PoolSuggestion>>> PoolSuggestionsAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<PoolSuggestion>>(ct => http.GetAsync($"api/matches/{matchId}/pool-suggestions", ct), cancellationToken);

    /// <summary>Dilim 27: havuzdan davet (kaynak <c>Pool</c>); tanımadığın biri de, bu maçın havuzunda görünüyorsa.</summary>
    public Task<ApiResult> InviteFromPoolAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            ct => http.PostAsJsonAsync($"api/matches/{matchId}/invitations", new { playerId, source = RequestSource.Pool }, ApiJson.Options, ct),
            cancellationToken);

    /// <summary>Sana uygun maçlar (Dilim 20). Hiçbir şey yazmaz; profilsiz hesaba boş liste.</summary>
    public Task<ApiResult<List<MatchSuggestion>>> SuggestionsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<MatchSuggestion>>(ct => http.GetAsync("api/me/match-suggestions", ct), cancellationToken);

    /// <summary>
    /// Id ile davet: yalnızca birlikte oynadıklarına (sunucu kontrol eder, 403 <c>invitation.not_teammate</c>). Dilim 20'den beri
    /// bu liste maçın davet önerisi: kaynak <c>Suggestion</c>.
    /// </summary>
    /// <summary>Dilim 26: arkadaşın profilinden "Maçıma davet et"; öneriden gelmediği için ölçüm kaynağı yok.</summary>
    public Task<ApiResult> InviteFriendAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync($"api/matches/{matchId}/invitations", new { playerId }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> InviteTeammateAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            ct => http.PostAsJsonAsync($"api/matches/{matchId}/invitations", new { playerId, source = RequestSource.Suggestion }, ApiJson.Options, ct),
            cancellationToken);

    /// <summary>Dilim 17: +1'ler listeyle (Id'li kalır, Id'siz eklenir, listede olmayan çıkar).</summary>
    public Task<ApiResult> UpdateCapacityAsync(Guid matchId, int? teamSize, IReadOnlyList<GuestRow> guests, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync(
            $"api/matches/{matchId}/capacity", new { teamSize, guests = guests.Select(g => g.ToRequest()).ToList() }, ApiJson.Options, ct),
            cancellationToken);

    public Task<ApiResult> UpdateCapacityAsync(Guid matchId, int? teamSize, int? externalPlayerCount, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/capacity", new { teamSize, externalPlayerCount }, ApiJson.Options, ct), cancellationToken);

    /// <summary>Kadro düzeni (Dilim 16): bütün düzen tek istekte. Rakipli maçta <paramref name="formationB"/> null.</summary>
    public Task<ApiResult> ArrangeLineupAsync(
        Guid matchId, string formationA, string? formationB, IReadOnlyList<LineupPlacement> placements, CancellationToken cancellationToken = default) =>
        ArrangeLineupAsync(matchId, formationA, formationB, placements, [], cancellationToken);

    /// <summary>Dilim 17: +1'lerin yerleriyle.</summary>
    public Task<ApiResult> ArrangeLineupAsync(
        Guid matchId, string formationA, string? formationB, IReadOnlyList<LineupPlacement> placements,
        IReadOnlyList<GuestPlacement> guestPlacements, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync(
            $"api/matches/{matchId}/lineup", new { formationA, formationB, placements, guestPlacements }, ApiJson.Options, ct), cancellationToken);

    /// <summary>
    /// "Takımları dengele" (Dilim 18): öneri, sunucu hiçbir şey yazmaz. "Uygula" <see cref="ArrangeLineupAsync(Guid, string, string?, IReadOnlyList{LineupPlacement}, IReadOnlyList{GuestPlacement}, CancellationToken)"/>.
    /// </summary>
    public Task<ApiResult<BalancePreview>> PreviewBalanceAsync(
        Guid matchId, IReadOnlyList<GuestLevel> guestLevels, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<BalancePreview>(ct => http.PostAsJsonAsync(
            $"api/matches/{matchId}/lineup/balance-preview", new { guestLevels }, ApiJson.Options, ct), cancellationToken);

    /// <summary>
    /// Dilim 25: organizatörün taslağının denge puanı (öneriyi elle değiştirdikçe). Gövde kaydetmenin gövdesi + +1 seviyeleri;
    /// sunucu hiçbir şey yazmaz.
    /// </summary>
    public Task<ApiResult<BalanceScore>> ScoreBalanceAsync(
        Guid matchId, string formationA, string? formationB, IReadOnlyList<LineupPlacement> placements,
        IReadOnlyList<GuestPlacement> guestPlacements, IReadOnlyList<GuestLevel> guestLevels, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<BalanceScore>(ct => http.PostAsJsonAsync(
            $"api/matches/{matchId}/lineup/balance-score",
            new { formationA, formationB, placements, guestPlacements, guestLevels },
            ApiJson.Options, ct), cancellationToken);

    /// <summary>"Otomatiğe dön": düzen silinir, sahayı sunucunun kuralı kurar.</summary>
    public Task<ApiResult> ResetLineupAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/matches/{matchId}/lineup", ct), cancellationToken);

    /// <summary>
    /// "Böyle mi oynadınız?" (Dilim 22): <paramref name="correction"/> yoksa "evet, böyle oynadık" (gövdesiz); varsa bütün düzen,
    /// <c>PUT …/lineup</c> ile aynı gövde.
    /// </summary>
    public Task<ApiResult> ConfirmPlayedLineupAsync(Guid matchId, Halisaha.Web.Matches.LineupSave? correction, CancellationToken cancellationToken = default) =>
        correction is { } c
            ? ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/played-lineup",
                new { formationA = c.FormationA, formationB = c.FormationB, placements = c.Placements, guestPlacements = c.GuestPlacements ?? [] },
                ApiJson.Options, ct), cancellationToken)
            : ApiCall.SendAsync(ct => http.PutAsync($"api/matches/{matchId}/played-lineup", content: null, ct), cancellationToken);

    public Task<ApiResult> RemoveFromRosterAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/matches/{matchId}/participants/{playerId}", ct), cancellationToken);

    /// <summary>Dilim 35: "her hafta tekrarla" anahtarı.</summary>
    public Task<ApiResult> SetWeeklyAsync(Guid matchId, bool enabled, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/weekly", new { enabled }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> CancelAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync($"api/matches/{matchId}/cancel", content: null, ct), cancellationToken);

    /// <summary>Dilim 30: skor isteğe bağlı; girilmezse gövde boş gider, sonra Yönet'ten girilir.</summary>
    public Task<ApiResult> CompleteAsync(Guid matchId, MatchScore? score = null, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            ct => score is null
                ? http.PostAsync($"api/matches/{matchId}/complete", content: null, ct)
                : http.PostAsJsonAsync($"api/matches/{matchId}/complete", new { scoreA = score.A, scoreB = score.B }, ApiJson.Options, ct),
            cancellationToken);

    public Task<ApiResult<AttendanceSheet>> AttendanceAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<AttendanceSheet>(ct => http.GetAsync($"api/matches/{matchId}/attendance", ct), cancellationToken);

    /// <summary>
    /// Uç toplu (hepsi ya da hiçbiri); ekranda her dokunuş tek oyuncu gönderir: yarım kalmış bir toplu form olmaz, her dokunuş
    /// ya yazılır ya yazılmaz.
    /// </summary>
    public Task<ApiResult> RecordAttendanceAsync(Guid matchId, Guid playerId, Attendance attendance, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync(
            $"api/matches/{matchId}/attendance", new { entries = new[] { new { playerId, attendance } } }, ApiJson.Options, ct),
            cancellationToken);

    public Task<ApiResult<RatingSheet>> RatingSheetAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<RatingSheet>(ct => http.GetAsync($"api/matches/{matchId}/ratings/mine", ct), cancellationToken);

    /// <summary>Puan bir kez verilir, değişmez (Dilim 9). Dilim 22: özellikleriyle (eski maçta boş liste).</summary>
    public Task<ApiResult> RateAsync(
        Guid matchId, Guid rateeId, int score, IReadOnlyList<AttributeRating> attributes, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync($"api/matches/{matchId}/ratings", new { rateeId, score, attributes }, ApiJson.Options, ct), cancellationToken);

    /// <summary>Maçın oyuncusuna oy (Dilim 22): bir kez, değişmez.</summary>
    public Task<ApiResult> VoteMvpAsync(Guid matchId, MvpCandidate candidate, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync(
            $"api/matches/{matchId}/mvp-vote", new { playerId = candidate.PlayerId, guestId = candidate.GuestId }, ApiJson.Options, ct), cancellationToken);

    private static Guid Required(Guid? requestId) =>
        requestId ?? throw new ArgumentException("This action needs the pending request's id.", nameof(requestId));
}

public enum RequestResponse { Accept, Reject, Withdraw }
