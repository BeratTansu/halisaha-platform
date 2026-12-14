using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Suggestions;

/// <summary>Aday havuzu (Dilim 26, A5): birlikte oynadıkların (Dilim 20) ya da arkadaşların ("Arkadaşlarım" sekmesi).</summary>
public enum InvitePool { Teammates = 1, Friends = 2 }

public sealed record SuggestInvitationsQuery(Guid ActorId, Guid MatchId, InvitePool Pool = InvitePool.Teammates);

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
    IFriendQueries friends,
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
        // Dilim 26: arkadaşlar aynı satıra çevrilir; birlikte oynanan maç sayısı burada bilinmez (0), sıra eşitlikte ada kalır.
        var pool = query.Pool == InvitePool.Friends
            ? (await friends.ListAsync(query.ActorId, cancellationToken))
                .Select(f => new TeammateResult(f.UserId, f.DisplayName, f.Position, 0, f.Since)).ToList()
            : await teammates.ListAsync(query.ActorId, ListTeammatesHandler.MaxTeammates, cancellationToken);
        var mates = pool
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
                    // Bu sekmelerde müsaitlik hesaplanmaz (havuz sekmesinin işi, Dilim 27).
                    ? MatchFit.Score(MatchFitInputs.Player(player, snapshots), fitMatch, available: false)
                    : new FitScore(0, [])))
            .OrderByDescending(x => x.Fit.Points)
            .ThenByDescending(x => x.Mate.MatchesTogether)
            .ThenByDescending(x => x.Mate.LastPlayedAt)
            .ThenBy(x => x.Mate.DisplayName, StringComparer.Ordinal)
            .ThenBy(x => x.Mate.PlayerId)
            .Select(x => new InviteSuggestionResult(
                x.Mate,
                [.. x.Fit.Reasons.Where(MatchFit.VisibleToOrganizer.Contains).Take(MatchFit.ShownReasons)]))
            .ToList();
    }
}
