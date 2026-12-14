using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Suggestions;

/// <summary>Bir havuz çifti: kural soruları, uyum ve oyuncunun hatları.</summary>
internal sealed record PoolCandidate(PoolMatchRow Match, PoolPlayerRow Player, PoolPair Pair, FitScore Fit);

/// <summary>
/// Bir ilin havuzu (Dilim 27): her (maç, oyuncu) çiftinin <see cref="PoolPair"/>'i ve uyumu, kenarlar ve toplu atama. Saf hesap;
/// okuma <see cref="IPoolQueries"/>'te, kural domain'de (<see cref="PoolRules"/>, <see cref="PoolAssignment"/>, <see cref="MatchFit"/>).
/// </summary>
internal static class PoolGraph
{
    /// <summary>İlde puanlanacak en çok açık maç, en erkenden (öneriyle aynı ölçek).</summary>
    public const int MaxMatches = 300;

    public static PoolPair PairOf(PoolFacts facts, PoolMatchRow match, PoolPlayerRow player, LineGaps gaps)
    {
        var availability = player.Availability;
        var open = gaps.Open;
        var lines = AvailabilityWindow.LinesOf(availability.Positions);
        var when = AvailabilityWindow.WhenOf(TimeZoneInfo.ConvertTime(match.Match.StartsAt, AvailabilityClock.Zone));
        var organizer = match.OrganizerId;
        var playerId = player.PlayerId;

        return new PoolPair(
            TimeCovered: availability.Covers(match.Match.StartsAt, AvailabilityClock.Zone),
            DistrictCovered: availability.DistrictIds.Contains(match.Match.DistrictId),
            PositionFits: availability.Positions == PositionSet.Any || open.Count == 0 || lines.Any(open.Contains),
            Blocked: facts.Blocked.Contains((organizer, playerId)),
            Related: organizer == playerId || facts.Related.Contains((match.Match.Id, playerId)),
            Busy: facts.Busy.GetValueOrDefault(playerId, [])
                .Any(start => AvailabilityWindow.WhenOf(TimeZoneInfo.ConvertTime(start, AvailabilityClock.Zone)) == when),
            KnowsOrganizer: facts.Known.Contains((organizer, playerId)),
            KnownOnly: availability.Visibility == AvailabilityVisibility.KnownOnly,
            PoolInvitedLast24Hours: facts.PoolInvited.Contains((organizer, playerId)),
            RejectedPoolInvitationLast7Days: facts.PoolRejected.Contains((organizer, playerId)));
    }

    /// <summary>
    /// Bütün çiftler; yalnızca havuzda görünenler (<see cref="PoolRules.IsEdge"/>). Uyum <see cref="MatchFit"/> ile, müsaitlik sinyali
    /// açık: hatlar müsaitlikte seçilenler, "Fark etmez" ise oynadığı hat (son maçlarından, yoksa profilinden).
    /// </summary>
    public static IReadOnlyList<PoolCandidate> Candidates(
        PoolFacts facts,
        IReadOnlyDictionary<Guid, SuggestionPlayerRow> players,
        IReadOnlyDictionary<Guid, PlayerStatsSnapshot> stats)
    {
        var candidates = new List<PoolCandidate>();
        foreach (var match in facts.Matches)
        {
            var fitMatch = MatchFitInputs.Match(match.Match, stats, knownPlayers: 0);
            foreach (var player in facts.Players)
            {
                if (!players.TryGetValue(player.PlayerId, out var profile))
                {
                    continue;
                }

                var pair = PairOf(facts, match, player, fitMatch.Gaps);
                if (!PoolRules.IsEdge(pair))
                {
                    continue;
                }

                IReadOnlyList<Position> lines = player.Availability.Positions == PositionSet.Any
                    ? [MatchFit.LineOf(profile.RecentLines, profile.Position)]
                    : AvailabilityWindow.LinesOf(player.Availability.Positions);
                var fit = MatchFit.Score(MatchFitInputs.PlayerWithLines(profile, stats, lines), fitMatch, available: true);
                candidates.Add(new PoolCandidate(match, player, pair, fit));
            }
        }

        return candidates;
    }

    /// <summary>Toplu atama (D6): maç → "Önerilen" oyuncular.</summary>
    public static IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> Assign(PoolFacts facts, IReadOnlyList<PoolCandidate> candidates) =>
        PoolAssignment.Assign(
            [.. facts.Matches.Select(m => new PoolMatch(
                m.Match.Id, Domain.Entities.Match.CountMissing(m.Match.Capacity, m.Match.ExternalPlayerCount, m.Match.RosterIds.Count)))],
            [.. facts.Players.Select(p => new PoolPlayer(p.PlayerId, p.PendingInvitations))],
            [.. candidates.Select(c => new PoolEdge(c.Match.Match.Id, c.Player.PlayerId, c.Fit.Points))]);
}
