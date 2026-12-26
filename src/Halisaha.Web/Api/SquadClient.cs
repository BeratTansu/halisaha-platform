using System.Net;
using System.Net.Http.Json;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Api;

/// <summary>Takımın her yerde görünen üçlüsü (Karar 42).</summary>
public sealed record SquadBadge(Guid Id, string Name, JerseyColor Color);

public sealed record MySquad(
    Guid Id, string Name, JerseyColor Color, string DistrictName, Tempo? Tempo, SquadRole MyRole, int MemberCount, int UnansweredMatches)
{
    public bool CanManage => MyRole != SquadRole.Player;
}

public sealed record MySquadInvitation(
    Guid Id, SquadBadge Squad, string DistrictName, Tempo? Tempo, int MemberCount, string InvitedBy, DateTimeOffset ExpiresAt);

public sealed record MySquads(IReadOnlyList<MySquad> Squads, IReadOnlyList<MySquadInvitation> Invitations);

/// <summary><see cref="PlayerId"/> yalnızca kaptana ve yardımcılara dolu.</summary>
public sealed record SquadMember(
    Guid? PlayerId, string DisplayName, Position Position, Jersey? Jersey, SquadRole Role, bool IsMe, bool IsActive = true);

/// <summary><see cref="MyAnswer"/>: varım, yokum ya da (null) cevap vermedim.</summary>
public sealed record SquadMatch(
    Guid MatchId, MatchType Type, DateTimeOffset StartsAt, int Capacity, int RosterCount, string VenueName, string DistrictName,
    bool? MyAnswer, bool OnRoster, bool IsOrganizer, bool IsAnnounced, int Coming, int Waiting, SquadBadge? Opponent = null,
    bool SeeksOpponent = false);

public sealed record SquadPendingInvitation(Guid Id, string DisplayName, DateTimeOffset ExpiresAt);

public sealed record SquadDetail(
    Guid Id, string Name, JerseyColor Color, int DistrictId, string DistrictName, int ProvinceId, Tempo? Tempo, SquadRole MyRole, int PlayedMatches,
    IReadOnlyList<SquadMember> Members, IReadOnlyList<SquadMatch> Upcoming, IReadOnlyList<SquadPendingInvitation> Invitations,
    SquadRecord? Record = null, IReadOnlyList<SquadLastResult>? LastResults = null, int OffersToAnswer = 0, int ApplicationsToAnswer = 0,
    bool SeeksPlayers = false)
{
    public bool CanManage => MyRole != SquadRole.Player;
}

/// <summary>"Takım bul"daki kart. <see cref="Positions"/> boşsa ilanı kapalı: birlikte oynadık ya da başvurum bekliyor.</summary>
public sealed record SeekingSquad(
    SquadBadge Squad, string DistrictName, int MemberCount, string CaptainName, Tempo? Tempo, IReadOnlyList<PositionChoice> Positions, bool IsMine,
    bool PlayedRecently, Guid? ApplicationId, bool CanApply);

public sealed record SquadApplicant(
    Guid Id, Guid PlayerId, string DisplayName, Position Position, Jersey? Jersey, int? Level, bool PlayedWithUs, DateTimeOffset SentAt);

public sealed record SquadGuest(
    Guid PlayerId, string DisplayName, Position Position, Jersey? Jersey, int? Level, DateTimeOffset PlayedAt, bool IsInvited);

/// <summary>"Topçu arıyoruz" sayfası; ilan kapalıysa <see cref="Until"/> boş.</summary>
public sealed record SquadApplications(
    SquadBadge Squad, IReadOnlyList<PositionChoice> Positions, DateTimeOffset? Until, int FreeSpots, IReadOnlyList<SquadApplicant> Applications,
    IReadOnlyList<SquadGuest> Guests);

/// <param name="Joined">Takım zaten davet etmişti: doğrudan girdim.</param>
public sealed record SquadApplied(Guid? Id, bool Joined);

public sealed record SquadLink(string Token, DateTimeOffset ExpiresAt, int JoinedCount);

/// <summary>Etkin bağlantı ya da yok.</summary>
public sealed record CurrentSquadLink(SquadLink? Link);

public sealed record SquadLinkPreview(
    Guid SquadId, string Name, JerseyColor Color, string DistrictName, Tempo? Tempo, int MemberCount, string CaptainName, DateTimeOffset ExpiresAt,
    bool IsMember);

public sealed record SquadJoined(Guid SquadId, string Name, bool AlreadyMember);

public sealed record SquadCreated(Guid Id);

/// <summary>Kadro seçme ekranındaki üye. <see cref="Answer"/>: varım, yokum, cevap yok.</summary>
public sealed record SquadCandidate(
    Guid PlayerId, string DisplayName, Position Position, Jersey? Jersey, bool? Answer, bool OnRoster, bool IsOrganizer, bool WasInLastRoster,
    SquadRole Role);

public sealed record SquadRoster(
    Guid MatchId, SquadBadge Squad, DateTimeOffset StartsAt, string VenueName, int Capacity, int GuestCount, bool IsOpen, bool IsListed,
    DateTimeOffset? AnnouncedAt, IReadOnlyList<string> Outsiders, IReadOnlyList<SquadCandidate> Players);

/// <summary>Maç sayfasındaki takım bölümü; sayılar ve cevabım yalnızca üyeye.</summary>
public sealed record MatchSquad(
    Guid Id, string Name, JerseyColor Color, bool IsAnnounced, bool IsListed, bool IsMember, bool CanManage, bool? MyAnswer, int? Coming, int? Waiting,
    Guid? OpponentMatchId = null, bool SeeksOpponent = false);

public sealed record HomeQuestion(
    Guid MatchId, SquadBadge Squad, MatchType Type, int TeamSize, DateTimeOffset StartsAt, string VenueName, string DistrictName, int Coming = 0);

public sealed record HomeRosterToChoose(Guid MatchId, SquadBadge Squad, DateTimeOffset StartsAt, int Coming, int Waiting);

public sealed record HomeStatsToApprove(Guid MatchId, DateTimeOffset StartsAt, string VenueName, int Declarations);

public sealed record HomeNextMatch(
    Guid MatchId, MatchType Type, int TeamSize, DateTimeOffset StartsAt, string VenueName, string DistrictName, SquadBadge? Squad, bool IsOrganizer,
    int RosterCount, int Capacity);

/// <summary>Yöneticisi olduğum takıma gelen rakip teklifleri.</summary>
public sealed record HomeOffers(SquadBadge Squad, int Count);

/// <summary>Yöneticisi olduğum takıma gelen başvurular.</summary>
public sealed record HomeApplications(SquadBadge Squad, int Count);

/// <summary>Rakibin yazdığı, onayımı bekleyen skor.</summary>
public sealed record HomeScoreToApprove(Guid MatchId, string OpponentName, int Us, int Them, DateTimeOffset StartsAt);

/// <summary>Maç davetindeki maç; haftalık soru da böyle gelir.</summary>
public sealed record HomeMatchInvitation(
    Guid MatchId, DateTimeOffset StartsAt, string VenueName, string DistrictName, string OrganizerDisplayName, bool IsWeekly = false);

/// <summary><c>GET /api/me/home</c>: sıradaki maçım ve benden cevap bekleyenler.</summary>
public sealed record HomeFeed(
    HomeNextMatch? Next, int UpcomingMatches, IReadOnlyList<HomeQuestion> Questions, IReadOnlyList<HomeRosterToChoose> RostersToChoose,
    IReadOnlyList<HomeStatsToApprove> StatsToApprove, IReadOnlyList<MySquadInvitation> SquadInvitations,
    IReadOnlyList<HomeMatchInvitation> MatchInvitations, IReadOnlyList<HomeOffers>? Offers = null,
    IReadOnlyList<HomeScoreToApprove>? ScoresToApprove = null, IReadOnlyList<HomeApplications>? Applications = null)
{
    public bool NothingWaits =>
        Questions.Count + RostersToChoose.Count + StatsToApprove.Count + SquadInvitations.Count + MatchInvitations.Count
        + (Offers?.Count ?? 0) + (ScoresToApprove?.Count ?? 0) + (Applications?.Count ?? 0) == 0;
}

/// <summary>Site yöneticisine: adı bildirilmiş takım.</summary>
public sealed record ReportedSquad(
    Guid SquadId, string Name, bool IsClosed, int MemberCount, int UpcomingMatches, DateTimeOffset FirstReportedAt, IReadOnlyList<SquadReportRow> Reports);

public sealed record SquadReportRow(string ReportedName, string? Note, DateTimeOffset CreatedAt);

public enum SquadModeration { Dismiss = 1, ResetName = 2, Close = 3 }

/// <summary>Ana sayfa ve kalıcı takım uçları (Karar 42).</summary>
public sealed class SquadClient(HttpClient http)
{
    public Task<ApiResult<HomeFeed>> HomeAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<HomeFeed>(ct => http.GetAsync("api/me/home", ct), cancellationToken);

    public Task<ApiResult<MySquads>> MineAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MySquads>(ct => http.GetAsync("api/me/squads", ct), cancellationToken);

    public Task<ApiResult<SquadDetail>> GetAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadDetail>(ct => http.GetAsync($"api/squads/{squadId}", ct), cancellationToken);

    public Task<ApiResult<SquadCreated>> CreateAsync(object body, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadCreated>(ct => http.PostAsJsonAsync("api/squads", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> EditAsync(Guid squadId, object body, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/squads/{squadId}", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> CloseAsync(Guid squadId, CancellationToken cancellationToken = default) => PostAsync($"api/squads/{squadId}/close", null, cancellationToken);

    public Task<ApiResult> LeaveAsync(Guid squadId, CancellationToken cancellationToken = default) => PostAsync($"api/squads/{squadId}/leave", null, cancellationToken);

    public Task<ApiResult> RemoveMemberAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squads/{squadId}/members/{playerId}", ct), cancellationToken);

    public Task<ApiResult> SetDeputyAsync(Guid squadId, Guid playerId, bool enabled, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/squads/{squadId}/members/{playerId}/deputy", new { enabled }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> TransferAsync(Guid squadId, Guid playerId, CancellationToken cancellationToken = default) =>
        PostAsync($"api/squads/{squadId}/captain", new { playerId }, cancellationToken);

    /// <summary>Etkin bağlantı; yoksa (204) <c>Link</c> boş.</summary>
    public async Task<ApiResult<CurrentSquadLink>> LinkAsync(Guid squadId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync($"api/squads/{squadId}/link", cancellationToken);
            return response.StatusCode == HttpStatusCode.NoContent
                ? ApiResult<CurrentSquadLink>.Ok(new CurrentSquadLink(null))
                : !response.IsSuccessStatusCode
                    ? ApiResult<CurrentSquadLink>.Failed(await ApiError.ReadAsync(response, cancellationToken))
                    : ApiResult<CurrentSquadLink>.Ok(new CurrentSquadLink(
                        await response.Content.ReadFromJsonAsync<SquadLink>(ApiJson.Options, cancellationToken)));
        }
        catch (HttpRequestException)
        {
            return ApiResult<CurrentSquadLink>.NoConnection;
        }
    }

    public Task<ApiResult<SquadLink>> CreateLinkAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadLink>(ct => http.PostAsync($"api/squads/{squadId}/link", null, ct), cancellationToken);

    public Task<ApiResult> RevokeLinkAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squads/{squadId}/link", ct), cancellationToken);

    /// <summary>Tanıdığını Id'siyle ya da birini oyuncu koduyla.</summary>
    public Task<ApiResult> InviteAsync(Guid squadId, Guid? playerId, string? playerCode, CancellationToken cancellationToken = default) =>
        PostAsync($"api/squads/{squadId}/invitations", new { playerId, playerCode }, cancellationToken);

    public Task<ApiResult> WithdrawInvitationAsync(Guid squadId, Guid invitationId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squads/{squadId}/invitations/{invitationId}", ct), cancellationToken);

    public Task<ApiResult> AnswerInvitationAsync(Guid invitationId, bool accept, CancellationToken cancellationToken = default) =>
        PostAsync($"api/me/squad-invitations/{invitationId}/{(accept ? "accept" : "reject")}", null, cancellationToken);

    public Task<ApiResult<IReadOnlyList<SeekingSquad>>> SeekingAsync(int districtId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<IReadOnlyList<SeekingSquad>>(ct => http.GetAsync($"api/squads/seeking?districtId={districtId}", ct), cancellationToken);

    public Task<ApiResult<SquadApplications>> ApplicationsAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadApplications>(ct => http.GetAsync($"api/squads/{squadId}/applications", ct), cancellationToken);

    /// <summary>"Topçu arıyoruz": açar ya da yeniler.</summary>
    public Task<ApiResult> OpenAdAsync(Guid squadId, IReadOnlyList<PositionChoice> positions, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/squads/{squadId}/player-ad", new { positions }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> CloseAdAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squads/{squadId}/player-ad", ct), cancellationToken);

    public Task<ApiResult<SquadApplied>> ApplyAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadApplied>(ct => http.PostAsync($"api/squads/{squadId}/applications", null, ct), cancellationToken);

    public Task<ApiResult> WithdrawApplicationAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/me/squad-applications/{applicationId}", ct), cancellationToken);

    public Task<ApiResult> AnswerApplicationAsync(Guid squadId, Guid applicationId, bool accept, CancellationToken cancellationToken = default) =>
        PostAsync($"api/squads/{squadId}/applications/{applicationId}/{(accept ? "accept" : "reject")}", null, cancellationToken);

    public Task<ApiResult<SquadLinkPreview>> PreviewLinkAsync(string token, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadLinkPreview>(ct => http.GetAsync($"api/squad-links/{Uri.EscapeDataString(token)}", ct), cancellationToken);

    public Task<ApiResult<SquadJoined>> AcceptLinkAsync(string token, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadJoined>(ct => http.PostAsync($"api/squad-links/{Uri.EscapeDataString(token)}/accept", null, ct), cancellationToken);

    /// <summary>"Var mısın?"</summary>
    public Task<ApiResult> AnswerMatchAsync(Guid matchId, bool coming, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/answer", new { coming }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<SquadRoster>> RosterAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadRoster>(ct => http.GetAsync($"api/matches/{matchId}/squad-roster", ct), cancellationToken);

    public Task<ApiResult> AnnounceAsync(Guid matchId, IReadOnlyCollection<Guid> playerIds, bool listOpenSpots, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/squad-roster", new { playerIds, listOpenSpots }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> HandOverAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/organizer", new { playerId }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> ReportAsync(Guid squadId, string? note, CancellationToken cancellationToken = default) =>
        PostAsync($"api/squads/{squadId}/reports", new { note }, cancellationToken);

    public Task<ApiResult<List<ReportedSquad>>> ReportedAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<ReportedSquad>>(ct => http.GetAsync("api/admin/squad-reports", ct), cancellationToken);

    public Task<ApiResult> ModerateAsync(Guid squadId, SquadModeration action, CancellationToken cancellationToken = default) =>
        PostAsync($"api/admin/squads/{squadId}/moderation", new { action }, cancellationToken);

    private Task<ApiResult> PostAsync(string url, object? body, CancellationToken cancellationToken) =>
        ApiCall.SendAsync(
            ct => body is null ? http.PostAsync(url, null, ct) : http.PostAsJsonAsync(url, body, ApiJson.Options, ct), cancellationToken);
}
