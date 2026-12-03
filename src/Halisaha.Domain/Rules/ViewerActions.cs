using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>A pending request between the match and the user: its id answers Withdraw, Accept and Decline.</summary>
public sealed record PendingRequestFact(Guid Id, RequestType Type);

/// <summary>
/// The stored facts about one user and one match, as a read query can fetch them without loading the entity.
/// </summary>
/// <param name="Pending">The one pending request of this pair, if any (business rule 9: at most one).</param>
/// <param name="ApplicationRejected">
/// The organizer once rejected this user's application. Only that direction blocks a new application; a declined invitation does not.
/// </param>
public sealed record ViewerFacts(bool IsOrganizer, bool IsParticipant, PendingRequestFact? Pending, bool ApplicationRejected);

/// <summary>The viewer block of the match page: how I stand, which request is mine, what I may press.</summary>
public sealed record MatchViewer(ViewerRelation Relation, Guid? RequestId, IReadOnlyList<ViewerAction> Actions);

/// <summary>
/// Which buttons the match page shows (Dilim 13). The server decides, not the client: web and mobile must not each keep a copy
/// of the request rules. This is a read-side summary of <see cref="RequestPolicy"/> and <c>Match.Withdraw</c>; a domain test
/// binds the two, so an action listed here is one the command would accept at the same moment, and the other way round.
/// </summary>
public static class ViewerActions
{
    private static readonly ViewerAction[] None = [];

    /// <summary>The relation alone (the search list needs no more): organizer → on the roster → pending invitation → pending application → rejected → none.</summary>
    public static ViewerRelation RelationOf(ViewerFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        if (facts.IsOrganizer)
        {
            return ViewerRelation.Organizer;
        }

        if (facts.IsParticipant)
        {
            return ViewerRelation.Participant;
        }

        return facts.Pending?.Type switch
        {
            RequestType.Invitation => ViewerRelation.Invited,
            RequestType.Application => ViewerRelation.Applicant,
            _ => facts.ApplicationRejected ? ViewerRelation.Rejected : ViewerRelation.None,
        };
    }

    /// <param name="state">The state the page shows; only Open and Full are "open and not started".</param>
    /// <param name="hasProfile">Without a player profile (the admin) nobody can apply (business rule 16).</param>
    public static MatchViewer For(MatchState state, ViewerFacts facts, bool hasProfile)
    {
        var relation = RelationOf(facts);
        var requestId = relation is ViewerRelation.Invited or ViewerRelation.Applicant ? facts.Pending!.Id : (Guid?)null;
        var openAndNotStarted = state is MatchState.Open or MatchState.Full;

        IReadOnlyList<ViewerAction> actions = !openAndNotStarted ? None : relation switch
        {
            // Managing the match (requests, capacity, cancel) is the organizer screens' job (Dilim 14).
            ViewerRelation.Organizer => None,
            ViewerRelation.Participant => [ViewerAction.Leave],
            ViewerRelation.Applicant => [ViewerAction.Withdraw],
            // Accepting adds me to the roster: a full match says no (409 match.full), so the button is not offered.
            ViewerRelation.Invited => state == MatchState.Open
                ? [ViewerAction.AcceptInvitation, ViewerAction.DeclineInvitation]
                : [ViewerAction.DeclineInvitation],
            ViewerRelation.Rejected => None,
            // Applying to a full match is allowed (Dilim 8, decision A): the application waits for a free spot.
            ViewerRelation.None => hasProfile ? [ViewerAction.Apply] : None,
            _ => throw new ArgumentOutOfRangeException(nameof(facts), relation, "Unknown relation."),
        };

        return new MatchViewer(relation, requestId, actions);
    }
}
