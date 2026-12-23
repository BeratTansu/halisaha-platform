using Halisaha.Api.Contracts.Matches;
using Halisaha.Application.Queries.Stats;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>GET /api/me/stats</c> (Dilim 30): <c>{ totals: { matches, goals, assists, mvps, won, drawn, lost }, matches: [...], page, hasMore }</c>.
/// Toplamlarda yalnızca onaylanmış değerler; galibiyet, beraberlik ve mağlubiyet yalnızca skoru girilmiş maçlardan.
/// </summary>
public sealed record MyStatsResponse(TotalsResponse Totals, IReadOnlyList<PlayedMatchResponse> Matches, int Page, bool HasMore)
{
    public static MyStatsResponse From(MyStatsResult r) => new(
        new TotalsResponse(r.Totals.Matches, r.Totals.Goals, r.Totals.Assists, r.Totals.Mvps, r.Totals.Won, r.Totals.Drawn, r.Totals.Lost),
        [.. r.Matches.Select(m => new PlayedMatchResponse(
            m.MatchId, m.StartsAt, m.VenueName, m.Type, m.OurScore, m.TheirScore, m.Outcome, StatLineResponse.From(m.Line), m.IsPending, m.IsMvp))],
        r.Page,
        r.HasMore);
}

public sealed record TotalsResponse(int Matches, int Goals, int Assists, int Mvps, int Won, int Drawn, int Lost);

/// <summary>Skor benim takımımın gözünden. <c>pending</c>: yazdın, organizatör henüz onaylamadı.</summary>
public sealed record PlayedMatchResponse(
    Guid MatchId, DateTimeOffset StartsAt, string VenueName, MatchType Type, int? OurScore, int? TheirScore, MatchOutcome? Outcome,
    StatLineResponse? Line, bool Pending, bool Mvp);

/// <summary><c>{ rank, userId, displayName, isMe, matches, goals, assists, jersey }</c>: arkadaş sıralamasında bir satır.</summary>
public sealed record RankedPlayerResponse(
    int Rank, Guid UserId, string DisplayName, bool IsMe, int Matches, int Goals, int Assists, JerseyResponse? Jersey)
{
    public static RankedPlayerResponse From(RankedPlayer p) =>
        new(p.Rank, p.UserId, p.DisplayName, p.IsMe, p.Matches, p.Goals, p.Assists, JerseyResponse.From(p.Jersey));
}
