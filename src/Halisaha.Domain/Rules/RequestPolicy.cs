using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Rules that need both a match and a request: who may act, when, and in which order the checks run.
/// Error priority: Shape (400) → Who (403) → When (409) → What (400/409).
/// The domain knows nothing about locks; the application layer loads the data inside a transaction.
/// </summary>
public static class RequestPolicy
{
    /// <summary>
    /// The player (the signed-in user) applies to the match. Creates a new Pending application; never changes the roster.
    /// What-order: <c>match.already_participant</c> → <c>request.pending_exists</c> → <c>request.rejected_before</c>.
    /// </summary>
    /// <param name="pairHistory">
    /// Every request ever made between this match and this player (all types, all statuses).
    /// A row for another match or player is a programming error: <see cref="InvalidOperationException"/>.
    /// </param>
    public static MatchRequest Apply(
        Match match, Guid playerId, IReadOnlyCollection<MatchRequest> pairHistory, DateTimeOffset now, RequestSource? source = null)
    {
        // Shape
        EnsurePlayerGiven(playerId);
        EnsureClientSource(source);

        // Who: the applicant is the signed-in user, so there is nothing to check.
        // Karar 42: a team match takes applications only while its manager has listed the open spots.
        if (match is { Status: MatchStatus.Open, IsListed: false } && !match.HasStarted(now) && !match.IsParticipant(playerId))
        {
            throw SquadErrors.NotListed();
        }

        return Send(match, playerId, RequestType.Application, pairHistory, now, source);
    }

    /// <summary>
    /// The organizer invites a player. Same checks as <see cref="Apply"/>, plus Who: only the organizer (403 <c>match.not_organizer</c>),
    /// and a last What (Dilim 10, decision 2B): pending invitations may not outnumber the free spots, so an invitation is a promise
    /// of a place (409 <c>invitation.limit_reached</c>; a full match takes no invitations). Applications have no such limit.
    /// </summary>
    /// <param name="pendingInvitations">
    /// Pending invitations of this match, counted after the match lock, so two invitations cannot both take the last spot.
    /// </param>
    public static MatchRequest Invite(
        Match match, Guid actorId, Guid playerId, IReadOnlyCollection<MatchRequest> pairHistory, int pendingInvitations, DateTimeOffset now,
        RequestSource? source = null)
    {
        // Shape
        EnsurePlayerGiven(playerId);
        EnsureClientSource(source);
        ArgumentOutOfRangeException.ThrowIfNegative(pendingInvitations);

        // Who
        match.EnsureOrganizer(actorId);

        var invitation = Send(match, playerId, RequestType.Invitation, pairHistory, now, source);

        // What, last: the rules about this player come before the count.
        if (pendingInvitations >= match.MissingPlayers)
        {
            throw RequestErrors.InvitationLimitReached();
        }

        return invitation;
    }

    /// <summary>
    /// "Bu hafta var mısın?" (Dilim 35): asks the regulars of a weekly match that was just opened. Each question is an ordinary invitation
    /// (same answer endpoints, same capacity rule), so no more are sent than there are free spots; the first in the list go first.
    /// The match is new, so no pair has a history.
    /// </summary>
    public static IReadOnlyList<MatchRequest> CallRegulars(Match match, IReadOnlyList<Guid> players, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(players);
        match.EnsureOpenAndNotStarted(now);

        var calls = new List<MatchRequest>();
        foreach (var playerId in players.Where(id => !match.IsParticipant(id)).Take(match.MissingPlayers))
        {
            calls.Add(new MatchRequest(match.Id, playerId, RequestType.Invitation, now, RequestSource.Weekly));
            match.Notify(NotificationType.WeeklyCall, playerId, match.OrganizerUserId, now);
        }

        return calls;
    }

    /// <summary>
    /// The receiving side accepts: the player joins the roster and the request becomes Accepted, both or neither.
    /// Order: responder → open and not started → pending → AddParticipant (may throw <c>match.full</c>) → MarkAccepted.
    /// Every check runs before the first change.
    /// </summary>
    public static void Accept(Match match, MatchRequest request, Guid actorId, DateTimeOffset now)
    {
        EnsureSameMatch(match, request);

        // Who
        if (actorId != ResponderOf(match, request))
        {
            throw RequestErrors.NotResponder();
        }

        // When
        match.EnsureOpenAndNotStarted(now);

        // What
        request.EnsurePending();

        // Change: AddParticipant checks capacity; if the match is full the request stays Pending.
        match.AddParticipant(request.PlayerId, now);
        request.MarkAccepted(now);

        // Dilim 35: haftalık soruya "varım" beklenen cevap, on üç bildirim olmasın; organizatör kadroda görür. "Yokum" bildirilir (yer açıldı).
        if (request.Source == RequestSource.Weekly)
        {
            return;
        }

        // Dilim 21: cevabı isteği gönderen taraf öğrenir.
        match.Notify(
            request.Type == RequestType.Application ? NotificationType.ApplicationAccepted : NotificationType.InvitationAccepted,
            CreatorOf(match, request), actorId, now);
    }

    /// <summary>
    /// The receiving side rejects. Order: responder → open and not started → pending. A full match does not block it.
    /// </summary>
    public static void Reject(Match match, MatchRequest request, Guid actorId, DateTimeOffset now)
    {
        EnsureSameMatch(match, request);

        // Who
        if (actorId != ResponderOf(match, request))
        {
            throw RequestErrors.NotResponder();
        }

        // When
        match.EnsureOpenAndNotStarted(now);

        // What (MarkRejected checks Pending through EnsurePending)
        request.MarkRejected(now);

        match.Notify(
            request switch
            {
                { Type: RequestType.Application } => NotificationType.ApplicationRejected,
                // Dilim 35: "bu hafta yokum" daveti reddetmek değildir; organizatör yerin açıldığını öğrenir.
                { Source: RequestSource.Weekly } => NotificationType.WeeklyDeclined,
                _ => NotificationType.InvitationRejected,
            },
            CreatorOf(match, request), actorId, now);
    }

    /// <summary>
    /// The sending side takes the request back. Order: creator → open and not started → pending. A full match does not block it.
    /// </summary>
    public static void Withdraw(Match match, MatchRequest request, Guid actorId, DateTimeOffset now)
    {
        EnsureSameMatch(match, request);

        // Who
        if (actorId != CreatorOf(match, request))
        {
            throw RequestErrors.NotCreator();
        }

        // When
        match.EnsureOpenAndNotStarted(now);

        // What (MarkWithdrawn checks Pending through EnsurePending)
        request.MarkWithdrawn(now);
    }

    /// <summary>
    /// Dilim 26 (B4): engelleyen ile engellenen arasındaki bekleyen maç daveti geri çekilir, iki yönde de (Ahmet'in maçına Mert'e
    /// ya da Mert'in maçına Ahmet'e). Sessiz: bildirim yok. Maç başlamış ya da kapanmış olsa da bekleyen davet kapanır. Davet
    /// değilse ya da bekleyen değilse dokunulmaz (sorgu yalnızca bekleyen davetleri getirir; bu ikinci savunma).
    /// </summary>
    public static void WithdrawForBlock(Match match, MatchRequest request, Guid first, Guid second, DateTimeOffset now)
    {
        EnsureSameMatch(match, request);
        var between = (match.OrganizerUserId == first && request.PlayerId == second)
            || (match.OrganizerUserId == second && request.PlayerId == first);
        if (!between)
        {
            throw new InvalidOperationException($"Request {request.Id} is not an invitation between the blocking pair.");
        }

        if (request.Type == RequestType.Invitation && request.Status == RequestStatus.Pending)
        {
            request.MarkWithdrawn(now);
        }
    }

    /// <summary>
    /// The organizer removes a player from the roster (Dilim 16). The match does the checks (who → when → what) and removes the
    /// participation; the request that put the player on the roster becomes Removed, so he cannot apply again (decision D2).
    /// </summary>
    /// <param name="accepted">The accepted request of this pair, if any. Null for a player who joined without one.</param>
    public static void RemoveFromRoster(Match match, MatchRequest? accepted, Guid actorId, Guid playerId, DateTimeOffset now)
    {
        if (accepted is not null)
        {
            EnsureSameMatch(match, accepted);
            if (accepted.PlayerId != playerId || accepted.Status != RequestStatus.Accepted)
            {
                throw new InvalidOperationException($"Request {accepted.Id} is not the accepted request of player {playerId}.");
            }
        }

        match.RemoveParticipant(actorId, playerId, now);
        accepted?.MarkRemoved(now);
    }

    /// <summary>The checks Apply and Invite share once Shape and Who have passed.</summary>
    private static MatchRequest Send(
        Match match, Guid playerId, RequestType type,
        IReadOnlyCollection<MatchRequest> pairHistory, DateTimeOffset now, RequestSource? source)
    {
        EnsurePairHistory(match, playerId, pairHistory);

        // When
        match.EnsureOpenAndNotStarted(now);

        // What: the current state comes before the past.
        if (match.IsParticipant(playerId))
        {
            throw MatchErrors.AlreadyParticipant();
        }

        if (pairHistory.Any(request => request.Status == RequestStatus.Pending))
        {
            throw RequestErrors.PendingExists();
        }

        // A player the organizer removed from the roster cannot apply again; the organizer can still invite him (Dilim 16, D2).
        if (type == RequestType.Application && pairHistory.Any(request => request.Status == RequestStatus.Removed))
        {
            throw RequestErrors.RemovedBefore();
        }

        // Only a rejection in the same direction blocks: the side that said no can still open the other way.
        if (pairHistory.Any(request => request.Type == type && request.Status == RequestStatus.Rejected))
        {
            throw RequestErrors.RejectedBefore();
        }

        var request = new MatchRequest(match.Id, playerId, type, now, source);

        // Dilim 21: isteği cevaplayacak taraf öğrenir (başvuruyu organizatör, daveti oyuncu). Geri çekme bildirilmez.
        match.Notify(
            type == RequestType.Application ? NotificationType.ApplicationReceived : NotificationType.InvitationReceived,
            ResponderOf(match, request), CreatorOf(match, request), now);

        return request;
    }

    /// <summary>Who answers the request: the organizer for an application, the player for an invitation.</summary>
    private static Guid ResponderOf(Match match, MatchRequest request)
    {
        return request.Type switch
        {
            RequestType.Application => match.OrganizerUserId,
            RequestType.Invitation => request.PlayerId,
            _ => throw new InvalidOperationException($"Unknown request type {request.Type}.")
        };
    }

    /// <summary>Who sent the request: the player for an application, the organizer for an invitation.</summary>
    private static Guid CreatorOf(Match match, MatchRequest request)
    {
        return request.Type switch
        {
            RequestType.Application => request.PlayerId,
            RequestType.Invitation => match.OrganizerUserId,
            _ => throw new InvalidOperationException($"Unknown request type {request.Type}.")
        };
    }

    private static void EnsurePlayerGiven(Guid playerId)
    {
        if (playerId == Guid.Empty)
        {
            throw MatchErrors.PlayerRequired();
        }
    }

    /// <summary>Dilim 35: a Weekly request holds a spot and its acceptance is silent, so only <see cref="CallRegulars"/> may create one.</summary>
    private static void EnsureClientSource(RequestSource? source)
    {
        if (source == RequestSource.Weekly)
        {
            throw RequestErrors.WeeklySourceReserved();
        }
    }

    // The two guards below catch programming errors in the application layer, not user mistakes.

    private static void EnsureSameMatch(Match match, MatchRequest request)
    {
        if (request.MatchId != match.Id)
        {
            throw new InvalidOperationException($"Request {request.Id} does not belong to match {match.Id}.");
        }
    }

    private static void EnsurePairHistory(Match match, Guid playerId, IReadOnlyCollection<MatchRequest> pairHistory)
    {
        if (pairHistory.Any(request => request.MatchId != match.Id || request.PlayerId != playerId))
        {
            throw new InvalidOperationException($"Pair history for match {match.Id} and player {playerId} contains another pair's request.");
        }
    }
}
