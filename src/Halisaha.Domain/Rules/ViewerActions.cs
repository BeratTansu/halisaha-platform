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
/// <param name="IsPresent">
/// On the roster and marked present (Dilim 14): only then may this user rate. The organizer is marked present by completing.
/// The search list leaves it false: it only asks for the relation.
/// </param>
/// <param name="RemovedFromRoster">The organizer once removed this user from the roster (Dilim 16): no new application.</param>
/// <param name="IsListed">Karar 42: false for a team match whose open spots are not offered to outsiders; nobody can apply.</param>
public sealed record ViewerFacts(
    bool IsOrganizer, bool IsParticipant, PendingRequestFact? Pending, bool ApplicationRejected, bool IsPresent = false, bool RemovedFromRoster = false,
    bool IsListed = true);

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

    /// <summary>
    /// The relation alone (the search list needs no more): organizer → on the roster → pending invitation → pending application
    /// → removed from the roster → rejected → none.
    /// </summary>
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
            _ when facts.RemovedFromRoster => ViewerRelation.Removed,
            _ => facts.ApplicationRejected ? ViewerRelation.Rejected : ViewerRelation.None,
        };
    }

    /// <param name="state">The state the page shows; only Open and Full are "open and not started".</param>
    /// <param name="hasProfile">Without a player profile (the admin) nobody can apply (business rule 16).</param>
    /// <param name="windows">After completion: attendance and rating windows, from the same rule the commands use.</param>
    public static MatchViewer For(MatchState state, ViewerFacts facts, bool hasProfile, PostMatchWindows windows)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var relation = RelationOf(facts);
        var requestId = relation is ViewerRelation.Invited or ViewerRelation.Applicant ? facts.Pending!.Id : (Guid?)null;

        var actions = new List<ViewerAction>(RequestActions(state, relation, hasProfile && facts.IsListed));

        // Dilim 14: the organizer's screen is offered while one of its commands can still run there: requests, invitations,
        // capacity and cancel before the start; complete once started; after completion attendance, and (Dilim 30) the score and the
        // approval of goals and assists, which stay open longer.
        if (relation == ViewerRelation.Organizer
            && (state is MatchState.Open or MatchState.Full or MatchState.Started
                || (state == MatchState.Completed && (windows.AttendanceOpen || windows.StatsApprovalOpen))))
        {
            actions.Add(ViewerAction.Manage);
        }

        // Rating: someone marked present, in the rating window (RatingPolicy's "who" and "when"; "whom" is the sheet's job).
        if (state == MatchState.Completed && windows.RatingOpen && facts.IsPresent)
        {
            actions.Add(ViewerAction.Rate);
        }

        return new MatchViewer(relation, requestId, actions);
    }

    private static IReadOnlyList<ViewerAction> RequestActions(MatchState state, ViewerRelation relation, bool hasProfile)
    {
        var openAndNotStarted = state is MatchState.Open or MatchState.Full;

        return !openAndNotStarted ? None : relation switch
        {
            // The organizer's buttons live on the organizer's screen (Manage, above).
            ViewerRelation.Organizer => None,
            ViewerRelation.Participant => [ViewerAction.Leave],
            ViewerRelation.Applicant => [ViewerAction.Withdraw],
            // Accepting adds me to the roster: a full match says no (409 match.full), so the button is not offered.
            ViewerRelation.Invited => state == MatchState.Open
                ? [ViewerAction.AcceptInvitation, ViewerAction.DeclineInvitation]
                : [ViewerAction.DeclineInvitation],
            ViewerRelation.Rejected => None,
            // Removed from the roster: no new application (request.removed_before); only the organizer's invitation brings him back.
            ViewerRelation.Removed => None,
            // Applying to a full match is allowed (Dilim 8, decision A): the application waits for a free spot.
            ViewerRelation.None => hasProfile ? [ViewerAction.Apply] : None,
            _ => throw new ArgumentOutOfRangeException(nameof(relation), relation, "Unknown relation."),
        };
    }
}
