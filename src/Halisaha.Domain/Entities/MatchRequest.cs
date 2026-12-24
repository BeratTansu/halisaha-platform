using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Entities;

/// <summary>
/// One application (player → match) or invitation (organizer → player).
/// Created and changed only through <see cref="Rules.RequestPolicy"/>, which knows the match and the actor;
/// this class only guards its own state transitions.
/// </summary>
public class MatchRequest
{
    public Guid Id { get; private set; }
    public Guid MatchId { get; private set; }
    public Guid PlayerId { get; private set; }
    public RequestType Type { get; private set; }
    public RequestStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Where it was sent from (Dilim 20); <c>null</c> when unknown. Measurement, except for Pool and Weekly: see <see cref="RequestSource"/>.</summary>
    public RequestSource? Source { get; private set; }

    /// <summary>
    /// When the request was last closed: left Pending (Accepted, Rejected or Withdrawn), or, for an accepted one, when the
    /// organizer removed the player from the roster (Removed, Dilim 16). Status tells which.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    private MatchRequest() { } // EF Core

    internal MatchRequest(Guid matchId, Guid playerId, RequestType type, DateTimeOffset now, RequestSource? source = null)
    {
        if (source is { } given && !Enum.IsDefined(given))
        {
            throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown request source.");
        }

        Id = Guid.NewGuid();
        MatchId = matchId;
        PlayerId = playerId;
        Type = type;
        Status = RequestStatus.Pending;
        CreatedAt = now;
        Source = source;
    }

    internal void EnsurePending()
    {
        if (Status != RequestStatus.Pending)
        {
            throw RequestErrors.NotPending();
        }
    }

    internal void MarkAccepted(DateTimeOffset now)
    {
        EnsurePending();

        Status = RequestStatus.Accepted;
        ClosedAt = now;
    }

    internal void MarkRejected(DateTimeOffset now)
    {
        EnsurePending();

        Status = RequestStatus.Rejected;
        ClosedAt = now;
    }

    /// <summary>The player of this accepted request was removed from the roster (Dilim 16). Only an accepted request can be.</summary>
    internal void MarkRemoved(DateTimeOffset now)
    {
        if (Status != RequestStatus.Accepted)
        {
            throw new InvalidOperationException($"Request {Id} is {Status}; only an accepted request can be marked removed.");
        }

        Status = RequestStatus.Removed;
        ClosedAt = now;
    }

    internal void MarkWithdrawn(DateTimeOffset now)
    {
        EnsurePending();

        Status = RequestStatus.Withdrawn;
        ClosedAt = now;
    }
}
