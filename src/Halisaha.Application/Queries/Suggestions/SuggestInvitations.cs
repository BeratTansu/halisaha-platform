using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Suggestions;

public sealed record SuggestInvitationsQuery(Guid ActorId, Guid MatchId);

/// <summary>
/// Davet edilebilecek bir oyuncu: birlikte oynadıklarındaki satırın aynısı ve organizatöre gösterilebilen gerekçeler
/// (<see cref="MatchFit.VisibleToOrganizer"/>; karar 20-5).
/// </summary>
public sealed record InviteSuggestionResult(TeammateResult Teammate, IReadOnlyList<FitReason> Reasons);

/// <summary>
/// Organizatöre davet önerisi (Dilim 20, karar 20-2 O2). HİÇBİR ŞEY YAZMAZ. Aday havuzu yalnızca organizatörün birlikte
/// oynadıkları: yeni bir görünürlük açılmaz, liste zaten <c>GET /api/me/teammates</c>'te. Sıra: maç yok (404) → kim (403) → ne
/// zaman (409: açık değil, başladı) → kadroda olanlar ve şu an davet edilemeyenler çıkar → aynı <see cref="MatchFit"/> → puanı
/// büyükten; eşitlikte daha çok birlikte oynanan, daha yakın zamanda oynanan, sonra Id. Eşik yok: bu bir sıralama, liste
/// kısalmaz. "Tanıdık" sinyali hep var (organizatörün kendisi kadroda).
/// </summary>
public sealed class SuggestInvitationsHandler(
    IMatchRepository matches,
    ISuggestionQueries suggestions,
    ITeammateQueries teammates,
    IPlayerStatsQueries stats,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<InviteSuggestionResult>> HandleAsync(SuggestInvitationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        // Kuralı maçın kendisi söyler; okuma kilitsiz, çünkü bir şey yazılmıyor.
        var match = await matches.GetWithRosterAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        match.EnsureCanSuggestInvitations(query.ActorId, timeProvider.GetUtcNow());

        var facts = await suggestions.GetMatchAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        var blocked = await suggestions.ListUninvitableAsync(query.MatchId, cancellationToken);
        var mates = (await teammates.ListAsync(query.ActorId, ListTeammatesHandler.MaxTeammates, cancellationToken))
            .Where(t => !facts.RosterIds.Contains(t.PlayerId) && !blocked.Contains(t.PlayerId))
            .ToList();
        if (mates.Count == 0)
        {
            return [];
        }

        var players = (await suggestions.GetPlayersAsync([.. mates.Select(t => t.PlayerId)], MatchFitInputs.RecentMatches, cancellationToken))
            .ToDictionary(p => p.PlayerId);
        var snapshots = await stats.GetAsync([.. facts.RosterIds.Concat(players.Keys).Distinct()], cancellationToken);
        var fitMatch = MatchFitInputs.Match(facts, snapshots, knownPlayers: 1);

        return mates
            .Select(mate => (
                Mate: mate,
                Fit: players.TryGetValue(mate.PlayerId, out var player)
                    ? MatchFit.Score(MatchFitInputs.Player(player, snapshots), fitMatch)
                    : new FitScore(0, [])))
            .OrderByDescending(x => x.Fit.Points)
            .ThenByDescending(x => x.Mate.MatchesTogether)
            .ThenByDescending(x => x.Mate.LastPlayedAt)
            .ThenBy(x => x.Mate.PlayerId)
            .Select(x => new InviteSuggestionResult(
                x.Mate,
                [.. x.Fit.Reasons.Where(MatchFit.VisibleToOrganizer.Contains).Take(MatchFit.ShownReasons)]))
            .ToList();
    }
}
