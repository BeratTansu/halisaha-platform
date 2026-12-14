using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Suggestions;

public sealed record SuggestPoolQuery(Guid ActorId, Guid MatchId);

/// <summary>
/// Havuzdan biri, organizatörün göreceği kadarıyla (D4): Id (davet için), kısa ad, müsaitlikte seçtiği pozisyonlar, toplu atamada
/// bu maça "Önerilen" mi ve organizatöre gösterilebilen gerekçeler ("X lazım"). Günler, ilçeler, görünürlük ve uyum puanı yok.
/// </summary>
public sealed record PoolSuggestionResult(
    Guid PlayerId, string DisplayName, IReadOnlyList<PositionSet> Positions, bool Recommended, IReadOnlyList<FitReason> Reasons);

/// <summary>
/// <c>GET /api/matches/{id}/pool-suggestions</c> (Dilim 27, V2 A "Müsait" sekmesi). HİÇBİR ŞEY YAZMAZ. Sıra: maç yok (404) → kim
/// (403) → ne zaman (409: açık değil, başladı) → ilin bütün havuzu ve açık maçları → çiftlerin kuralı (<see cref="PoolRules"/>) ve uyumu
/// → toplu atama (<see cref="PoolAssignment"/>) → bu maçın satırları: önce "Önerilen", sonra uyum, sonra bekleyen daveti az olan, sonra
/// Id. Atama ilin tamamında yapılır, her istekte yeniden: maçlar doldukça "Önerilen" başka maça kayabilir (kabul edilen risk).
/// </summary>
public sealed class SuggestPoolHandler(
    IMatchRepository matches,
    ISuggestionQueries suggestions,
    IPoolQueries pool,
    IPlayerStatsQueries stats,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<PoolSuggestionResult>> HandleAsync(SuggestPoolQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var now = timeProvider.GetUtcNow();
        var match = await matches.GetWithRosterAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        match.EnsureCanSuggestInvitations(query.ActorId, now);

        var row = await suggestions.GetMatchAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        var facts = await pool.GetAsync(row.ProvinceId, now, PoolGraph.MaxMatches, onlyPlayerId: null, cancellationToken);
        if (facts.Players.Count == 0 || facts.Matches.All(m => m.Match.Id != query.MatchId))
        {
            return [];
        }

        var players = (await suggestions.GetPlayersAsync([.. facts.Players.Select(p => p.PlayerId)], MatchFitInputs.RecentMatches, cancellationToken))
            .ToDictionary(p => p.PlayerId);
        var everyone = facts.Matches.SelectMany(m => m.Match.RosterIds).Concat(players.Keys).ToHashSet();
        var snapshots = await stats.GetAsync(everyone, cancellationToken);

        var candidates = PoolGraph.Candidates(facts, players, snapshots);
        var recommended = PoolGraph.Assign(facts, candidates).GetValueOrDefault(query.MatchId) ?? new HashSet<Guid>();

        return candidates
            .Where(c => c.Match.Match.Id == query.MatchId)
            .Select(c => (Candidate: c, Recommended: recommended.Contains(c.Player.PlayerId)))
            .OrderByDescending(x => x.Recommended)
            .ThenByDescending(x => x.Candidate.Fit.Points)
            .ThenBy(x => x.Candidate.Player.PendingInvitations)
            .ThenBy(x => x.Candidate.Player.PlayerId)
            .Select(x => new PoolSuggestionResult(
                x.Candidate.Player.PlayerId,
                x.Candidate.Player.DisplayName,
                Singles(x.Candidate.Player.Availability.Positions),
                x.Recommended,
                [.. x.Candidate.Fit.Reasons.Where(MatchFit.VisibleToOrganizer.Contains).Take(MatchFit.ShownReasons)]))
            .ToList();
    }

    private static IReadOnlyList<PositionSet> Singles(PositionSet positions) =>
        positions == PositionSet.Any
            ? [PositionSet.Any]
            : [.. Enum.GetValues<Position>().Select(AvailabilityWindow.Of).Where(p => (positions & p) != 0)];
}
