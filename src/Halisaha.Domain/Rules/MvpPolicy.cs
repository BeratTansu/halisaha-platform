using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// "Maçın oyuncusu" (Dilim 22, N22-8). Members marked present vote, once, for another present member (either team) or a +1;
/// nobody votes for himself and a +1 does not vote. The result is announced when every present member has voted, or at the
/// latest when <see cref="MatchRules.MvpVotingWindow"/> after completion has passed; with fewer than
/// <see cref="MatchRules.MinMvpVotes"/> counted votes there is no MVP. A tie is shared. The announcement is an event, stored once
/// (<see cref="Match.RevealMvp"/>).
/// Error priority as in rating: Shape (400) → Who (403) → When (409) → What (409).
/// </summary>
public static class MvpPolicy
{
    /// <param name="matchVotes">Every vote already given in this match (all voters). A row of another match is a bug.</param>
    public static MvpVote Vote(Match match, Guid voterId, MvpCandidate candidate, IReadOnlyCollection<MvpVote> matchVotes, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(matchVotes);
        EnsureVotesOf(match, matchVotes);

        // Shape
        if (!candidate.IsValid)
        {
            throw DomainException.Validation("mvp.invalid_candidate", "Vote for exactly one member or one +1.");
        }

        if (candidate.PlayerId == voterId)
        {
            throw DomainException.Validation("mvp.self_vote", "Players cannot vote for themselves.");
        }

        // Who
        var voter = match.ParticipationOf(voterId)
            ?? throw DomainException.Forbidden("mvp.not_participant", "Only players of this match can vote in it.");

        // When
        if (match.Status != MatchStatus.Completed)
        {
            throw DomainException.Conflict("mvp.match_not_completed", "Voting opens only after the match is completed.");
        }

        if (!match.IsMvpVotingOpen(now))
        {
            throw DomainException.Conflict("mvp.voting_closed", "Voting for the player of the match has closed.");
        }

        // What
        if (voter.Attendance != Attendance.Present)
        {
            throw DomainException.Conflict("mvp.voter_not_present", "Only players marked present can vote.");
        }

        if (!IsCandidate(match, candidate) && !(match.Opponent is { } other && IsCandidate(other, candidate)))
        {
            throw DomainException.Conflict("mvp.candidate_not_present", "Only present members and +1s can be voted for.");
        }

        if (matchVotes.Any(v => v.VoterId == voterId))
        {
            throw AlreadyVoted();
        }

        return new MvpVote(match.Id, voterId, candidate, now);
    }

    /// <summary>Infrastructure throws this too, when the (MatchId, VoterId) unique index rejects a race.</summary>
    public static DomainException AlreadyVoted() =>
        DomainException.Conflict("mvp.already_voted", "You have already voted in this match.");

    /// <summary>
    /// The votes that count now: the voter is still marked present and the candidate is still a present member or a +1 of the
    /// match (attendance can be corrected within its window).
    /// </summary>
    public static IReadOnlyList<MvpVote> Counted(Match match, IReadOnlyCollection<MvpVote> matchVotes) =>
        [.. matchVotes.Where(v => Sides(match).Any(side => side.Id == v.MatchId && side.ParticipationOf(v.VoterId)?.Attendance == Attendance.Present)
            && Sides(match).Any(side => IsCandidate(side, v.Candidate)))];

    /// <summary>Every present member has a counted vote: the result need not wait for the window.</summary>
    public static bool EveryoneVoted(Match match, IReadOnlyCollection<MvpVote> matchVotes)
    {
        var present = Sides(match).SelectMany(side => side.Participations).Where(p => p.Attendance == Attendance.Present).Select(p => p.PlayerId).ToHashSet();
        return present.Count > 0 && present.SetEquals(Counted(match, matchVotes).Select(v => v.VoterId));
    }

    /// <summary>
    /// The winners: most counted votes, shared on a tie; none under <see cref="MatchRules.MinMvpVotes"/>. A paired match (Karar 42-7) has one
    /// player of the match across both teams: a tie goes first to the most votes from the other team, then to the winning team, then to nobody.
    /// </summary>
    public static IReadOnlyList<MvpCandidate> Winners(Match match, IReadOnlyCollection<MvpVote> matchVotes)
    {
        var counted = Counted(match, matchVotes);
        if (counted.Count < MatchRules.MinMvpVotes)
        {
            return [];
        }

        var tally = counted.GroupBy(v => v.Candidate).Select(g => (Candidate: g.Key, Votes: g.Count())).ToList();
        var most = tally.Max(t => t.Votes);
        List<MvpCandidate> best = [.. tally.Where(t => t.Votes == most).Select(t => t.Candidate)];
        if (match.Opponent is null || best.Count == 1)
        {
            return best;
        }

        var fromOpponent = best.ToDictionary(c => c, c => counted.Count(v => v.Candidate == c && v.MatchId != SideOf(match, c).Id));
        best = [.. best.Where(c => fromOpponent[c] == fromOpponent.Values.Max())];
        if (best.Count > 1)
        {
            best = [.. best.Where(c => SideOf(match, c).Score is { } score && score.A > score.B)];
        }

        return best.Count == 1 ? best : [];
    }

    /// <summary>The candidate is in this match's own roster (or +1s), not the opponent's.</summary>
    internal static bool IsOwn(Match match, MvpCandidate candidate) =>
        candidate.PlayerId is { } playerId ? match.IsParticipant(playerId) : match.Guests.Any(g => g.Id == candidate.GuestId);

    private static IReadOnlyList<Match> Sides(Match match) => match.Opponent is { } opponent ? [match, opponent] : [match];

    private static Match SideOf(Match match, MvpCandidate candidate) => Sides(match).Single(side => IsOwn(side, candidate));

    internal static void EnsureVotesOf(Match match, IReadOnlyCollection<MvpVote> matchVotes)
    {
        if (matchVotes.Any(v => Sides(match).All(side => side.Id != v.MatchId)))
        {
            throw new InvalidOperationException($"The votes of match {match.Id} contain another match's vote.");
        }
    }

    private static bool IsCandidate(Match match, MvpCandidate candidate) =>
        candidate.PlayerId is { } playerId
            ? match.ParticipationOf(playerId)?.Attendance == Attendance.Present
            : match.Guests.Any(g => g.Id == candidate.GuestId);
}
