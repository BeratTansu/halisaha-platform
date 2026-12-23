using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Stats;

public sealed record GetMatchStatsQuery(Guid ActorId, Guid MatchId);

/// <summary>
/// Maçın sonucu ve golcüleri (Dilim 30): giriş yapmış herkese aynı, kadro gibi. Onaylanmamış beyan "onay bekliyor" diye görünür. Kendi
/// kaydım ve organizatörün onay listesi yalnızca sahibine. Golü ve asisti sıfır olan golcü listesinde yok. 404 maç yok.
/// </summary>
public sealed class GetMatchStatsHandler(IStatsQueries stats, TimeProvider timeProvider)
{
    public async Task<MatchStatsResult> HandleAsync(GetMatchStatsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var match = await stats.GetMatchAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        if (match is not { Status: MatchStatus.Completed, HasPlayedLineup: true, CompletedAt: { } completedAt })
        {
            return new MatchStatsResult(match.Type, match.Score, match.OrganizerDisplayName, [], null, null, null);
        }

        var windows = PostMatchWindows.Of(match.Status, completedAt, timeProvider.GetUtcNow());
        var present = match.Players.Where(p => p.Attendance == Attendance.Present).ToList();
        var me = present.SingleOrDefault(p => p.PlayerId == query.ActorId);

        var scorers = present
            .Where(p => (p.Approved ?? p.Declared) is not null)
            .Select(p => new ScorerResult(
                p.DisplayName, false, p.PlayerId == query.ActorId, p.Team!.Value, (p.Approved ?? p.Declared)!.Value, p.Approved is null, p.Jersey))
            .Concat(match.Guests
                .Where(g => g.Stats is not null)
                .Select(g => new ScorerResult(g.DisplayName, true, false, g.Team!.Value, g.Stats!.Value, false, null)))
            .Where(s => s.Line.Goals + s.Line.Assists > 0)
            .OrderByDescending(s => s.Line.Goals).ThenByDescending(s => s.Line.Assists)
            .ToList();

        return new MatchStatsResult(
            match.Type,
            match.Score,
            match.OrganizerDisplayName,
            scorers,
            me is null ? null : new MyMatchStats(me.Declared, me.Approved),
            me is { Approved: null } && windows.StatsDeclarationOpen ? completedAt + MatchRules.StatsDeclarationWindow : null,
            query.ActorId != match.OrganizerUserId
                ? null
                : new ApprovalSheet(
                    completedAt + MatchRules.StatsApprovalWindow,
                    windows.StatsApprovalOpen,
                    [.. present.Select(p => new ApprovalRow(
                        p.PlayerId, p.DisplayName, p.PlayerId == query.ActorId, p.Team!.Value, p.Declared, p.Approved, p.Jersey))],
                    [.. match.Guests.Select(g => new GuestApprovalRow(g.GuestId, g.DisplayName, g.Team!.Value, g.Stats))]));
    }
}
