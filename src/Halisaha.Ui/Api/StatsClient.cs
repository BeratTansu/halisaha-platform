using System.Net.Http.Json;

namespace Halisaha.Web.Api;

public enum StatKind { Goals = 1, Assists = 2 }

public enum MatchOutcome { Won = 1, Drawn = 2, Lost = 3 }

public enum RankBy { Goals = 1, Assists = 2 }

/// <summary>Bir takımın golleri ya da asistleri skoru kaç aşıyor (Dilim 30).</summary>
public sealed record StatOverflow(Team Team, StatKind Kind, int Excess);

public sealed record StatLine(int Goals, int Assists);

/// <summary>Karma maçta Takım 1 ve Takım 2, rakipli maçta biz ve rakip.</summary>
public sealed record MatchScore(int A, int B);

/// <summary>Golü ya da asisti olan biri; <see cref="Pending"/> "onay bekliyor".</summary>
public sealed record Scorer(
    string? DisplayName, bool IsGuest, bool IsMe, Team Team, int Goals, int Assists, bool Pending, Jersey? Jersey = null);

public sealed record MyMatchStats(StatLine? Declared, StatLine? Approved);

public sealed record ApprovalRow(
    Guid PlayerId, string DisplayName, bool IsMe, Team Team, StatLine? Declared, StatLine? Approved, Jersey? Jersey = null);

public sealed record GuestApproval(Guid GuestId, string? DisplayName, Team Team, StatLine? Line);

/// <summary>Organizatörün listesi; yalnızca ona gelir.</summary>
public sealed record StatApprovals(
    DateTimeOffset OpenUntil, bool IsOpen, IReadOnlyList<ApprovalRow> Players, IReadOnlyList<GuestApproval> Guests);

/// <summary><c>GET /api/matches/{id}/stats</c>. <see cref="DeclarableUntil"/> doluysa kendi golümü yazabilirim.</summary>
public sealed record MatchStats(
    MatchType Type, MatchScore? Score, string OrganizerName, IReadOnlyList<Scorer> Scorers, MyMatchStats? Mine,
    DateTimeOffset? DeclarableUntil, StatApprovals? Approvals);

public sealed record StatTotals(int Matches, int Goals, int Assists, int Mvps, int Won, int Drawn, int Lost);

public sealed record PlayedMatch(
    Guid MatchId, DateTimeOffset StartsAt, string VenueName, MatchType Type, int? OurScore, int? TheirScore, MatchOutcome? Outcome,
    StatLine? Line, bool Pending, bool Mvp);

public sealed record MyStats(StatTotals Totals, IReadOnlyList<PlayedMatch> Matches, int Page, bool HasMore);

public sealed record RankedPlayer(
    int Rank, Guid UserId, string DisplayName, bool IsMe, int Matches, int Goals, int Assists, Jersey? Jersey = null);

/// <summary>Skor, gol ve asist uçları (Dilim 30).</summary>
public sealed class StatsClient(HttpClient http)
{
    public Task<ApiResult<MatchStats>> MatchAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MatchStats>(ct => http.GetAsync($"api/matches/{matchId}/stats", ct), cancellationToken);

    public Task<ApiResult> EnterScoreAsync(Guid matchId, MatchScore score, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(
            ct => http.PutAsJsonAsync($"api/matches/{matchId}/score", new { scoreA = score.A, scoreB = score.B }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> DeclareAsync(Guid matchId, StatLine line, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/stats/mine", line, ApiJson.Options, ct), cancellationToken);

    /// <summary>Üyeler gördüğüm beyanla birlikte gider: bu sırada değiştiyse sunucu 409 der.</summary>
    public Task<ApiResult> ApproveAsync(
        Guid matchId, IEnumerable<(ApprovalRow Row, StatLine Line)> players, IEnumerable<(Guid GuestId, StatLine Line)> guests,
        CancellationToken cancellationToken = default)
    {
        var body = new
        {
            players = players.Select(p => new
            {
                playerId = p.Row.PlayerId,
                declaredGoals = p.Row.Declared?.Goals,
                declaredAssists = p.Row.Declared?.Assists,
                goals = p.Line.Goals,
                assists = p.Line.Assists,
            }).ToList(),
            guests = guests.Select(g => new { guestId = g.GuestId, goals = g.Line.Goals, assists = g.Line.Assists }).ToList(),
        };
        return ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/stats/approvals", body, ApiJson.Options, ct), cancellationToken);
    }

    public Task<ApiResult<MyStats>> MineAsync(int page = 1, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<MyStats>(ct => http.GetAsync($"api/me/stats?page={page}", ct), cancellationToken);

    public Task<ApiResult<List<RankedPlayer>>> RankingAsync(RankBy by, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<RankedPlayer>>(ct => http.GetAsync($"api/me/friends/ranking?by={by}", ct), cancellationToken);
}
