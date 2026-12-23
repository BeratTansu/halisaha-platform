using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Queries.Stats;

public sealed record GetMyStatsQuery(Guid ActorId, int? Page);

/// <summary>
/// Oynadığım bir maç. <c>OurScore</c>, <c>TheirScore</c> benim takımımın gözünden; skor girilmediyse ikisi de boş, sonuç da yok.
/// <c>IsPending</c>: yazdım, onay bekliyor (toplamlarda sayılmadı).
/// </summary>
public sealed record PlayedMatchResult(
    Guid MatchId, DateTimeOffset StartsAt, string VenueName, MatchType Type, int? OurScore, int? TheirScore, MatchOutcome? Outcome,
    StatLine? Line, bool IsPending, bool IsMvp);

public sealed record MyStatsResult(PlayerTotals Totals, IReadOnlyList<PlayedMatchResult> Matches, int Page, bool HasMore);

/// <summary>İstatistiklerim (Dilim 30): toplamlar ve maç geçmişi, sayfa sayfa. 400 sayfa 1'den küçük; 403 <c>profile.required</c>.</summary>
public sealed class GetMyStatsHandler(IStatsQueries stats, IUserQueries users)
{
    public const int PageSize = 10;
    public const int MaxPage = 1000;

    public async Task<MyStatsResult> HandleAsync(GetMyStatsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = query.Page ?? 1;
        if (page is < 1 or > MaxPage)
        {
            throw Domain.Common.DomainException.Validation("stats.invalid_page", $"Page must be between 1 and {MaxPage}.");
        }

        if (!await users.HasPlayerProfileAsync(query.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        var totals = (await stats.GetTotalsAsync([query.ActorId], cancellationToken))[query.ActorId];
        var rows = await stats.ListPlayedAsync(query.ActorId, (page - 1) * PageSize, PageSize + 1, cancellationToken);
        return new MyStatsResult(totals, [.. rows.Take(PageSize).Select(Result)], page, rows.Count > PageSize);
    }

    private static PlayedMatchResult Result(PlayedMatchRow row)
    {
        var (score, team) = row is { ScoreA: { } a, ScoreB: { } b, Team: { } side } ? (new MatchScore(a, b), side) : ((MatchScore?)null, Team.A);
        var approved = row.ApprovedGoals is { } goals && row.ApprovedAssists is { } assists ? new StatLine(goals, assists) : (StatLine?)null;
        var declared = row.DeclaredGoals is { } g && row.DeclaredAssists is { } s ? new StatLine(g, s) : (StatLine?)null;
        return new PlayedMatchResult(
            row.MatchId, row.StartsAt, row.VenueName, row.Type,
            score?.Of(team), score?.Of(team == Team.A ? Team.B : Team.A), score?.OutcomeFor(team),
            approved ?? declared, approved is null && declared is not null, row.IsMvp);
    }
}
