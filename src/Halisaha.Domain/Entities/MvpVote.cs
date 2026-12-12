namespace Halisaha.Domain.Entities;

/// <summary>
/// One "player of the match" vote (Dilim 22, N22-8): a member who came votes for another member who came, or for a +1. Never
/// shown: only the result is. Immutable, one per voter per match (unique index), created only by
/// <see cref="Rules.MvpPolicy.Vote"/>. Deleted with the voter's account; a result already announced stays.
/// </summary>
public class MvpVote
{
    public Guid Id { get; private set; }

    public Guid MatchId { get; private set; }

    public Guid VoterId { get; private set; }

    /// <summary>The member voted for; <c>null</c> when the vote is for a +1.</summary>
    public Guid? CandidatePlayerId { get; private set; }

    /// <summary>The +1 voted for (<see cref="MatchGuest.Id"/>); <c>null</c> when the vote is for a member.</summary>
    public Guid? CandidateGuestId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    private MvpVote() { } // EF Core

    internal MvpVote(Guid matchId, Guid voterId, MvpCandidate candidate, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        MatchId = matchId;
        VoterId = voterId;
        (CandidatePlayerId, CandidateGuestId) = (candidate.PlayerId, candidate.GuestId);
        CreatedAt = now;
    }

    public MvpCandidate Candidate => new(CandidatePlayerId, CandidateGuestId);
}

/// <summary>A candidate: a member (<see cref="PlayerId"/>) or a +1 (<see cref="GuestId"/>), exactly one of them.</summary>
public readonly record struct MvpCandidate(Guid? PlayerId, Guid? GuestId)
{
    public bool IsValid => (PlayerId is { } p && p != Guid.Empty) != (GuestId is { } g && g != Guid.Empty);
}

/// <summary>
/// The announced player of the match (Dilim 22): one row per winner, shared on a tie. Owned by <see cref="Match"/> and written
/// once, when the result is announced (an event, stored once: N22-8).
/// </summary>
public class MatchMvp
{
    public Guid Id { get; private set; }

    public Guid? PlayerId { get; private set; }

    public Guid? GuestId { get; private set; }

    private MatchMvp() { } // EF Core

    internal MatchMvp(MvpCandidate winner)
    {
        Id = Guid.NewGuid();
        (PlayerId, GuestId) = (winner.PlayerId, winner.GuestId);
    }
}
