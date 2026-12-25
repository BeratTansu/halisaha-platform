using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;

namespace Halisaha.Domain.Errors;

/// <summary>Takım hataları (Karar 42). Üye olmayana takım, davetli olmayana davet "yok"tur (404).</summary>
public static class SquadErrors
{
    public static DomainException NotFound() => DomainException.NotFound("squad.not_found", "The team was not found.");

    public static DomainException NotManager() =>
        DomainException.Forbidden("squad.not_manager", "Only the captain or a deputy can do this.");

    public static DomainException NotCaptain() => DomainException.Forbidden("squad.not_captain", "Only the captain can do this.");

    public static DomainException MemberNotFound() => DomainException.NotFound("squad.member_not_found", "The player is not in the team.");

    public static DomainException AlreadyMember() => DomainException.Conflict("squad.already_member", "The player is already in the team.");

    public static DomainException AlreadyCaptain() => DomainException.Conflict("squad.already_captain", "The player is the captain.");

    public static DomainException CaptainCannotLeave() =>
        DomainException.Conflict("squad.captain_cannot_leave", "The captain must hand over the captaincy or close the team first.");

    public static DomainException Full() => DomainException.Conflict("squad.full", $"A team can have at most {Squad.MaxMembers} members.");

    public static DomainException TooManyDeputies() =>
        DomainException.Conflict("squad.too_many_deputies", $"A team can have at most {Squad.MaxDeputies} deputies.");

    public static DomainException TooManyMemberships() =>
        DomainException.Conflict("squad.too_many_memberships", $"A player can be in at most {Squad.MaxMemberships} teams.");

    public static DomainException TooManyCaptaincies() =>
        DomainException.Conflict("squad.too_many_captaincies", $"A player can be the captain of at most {Squad.MaxCaptaincies} teams.");

    public static DomainException HasUpcomingMatch() =>
        DomainException.Conflict("squad.has_upcoming_match", "Cancel the team's upcoming matches first.");

    public static DomainException LinkInvalid() => DomainException.NotFound("squad.link_invalid", "This invite link is no longer valid.");

    public static DomainException RemovedBefore() =>
        DomainException.Conflict("squad.removed_before", "You were removed from this team; a manager has to invite you.");

    public static DomainException InvitationPending() =>
        DomainException.Conflict("squad.invitation_pending", "The player already has an open invitation from this team.");

    public static DomainException InvitationUnavailable() =>
        DomainException.Conflict("squad.invitation_unavailable", "This player cannot be invited right now.");

    public static DomainException InvitationNotFound() =>
        DomainException.NotFound("squad.invitation_not_found", "No open team invitation was found.");

    public static DomainException NotSeekingPlayers() =>
        DomainException.Conflict("squad.not_seeking_players", "This team is not looking for players right now.");

    public static DomainException ApplicationPending() =>
        DomainException.Conflict("squad.application_pending", "You already have an open application to this team.");

    public static DomainException ApplicationUnavailable() =>
        DomainException.Conflict("squad.application_unavailable", "You cannot apply to this team right now.");

    public static DomainException ApplicationNotFound() =>
        DomainException.NotFound("squad.application_not_found", "No open application was found.");

    public static DomainException TooManyApplications() => DomainException.Conflict(
        "squad.too_many_applications", $"A player can have at most {SquadApplication.MaxPendingPerPlayer} open applications.");

    public static DomainException MatchTooClose() =>
        DomainException.Conflict("squad.match_too_close", "The team already has a match within two hours of this time.");

    public static DomainException NotSquadMatch() => DomainException.Conflict("match.not_squad_match", "This is not a team match.");

    public static DomainException NotMemberOfMatch() =>
        DomainException.Forbidden("match.not_squad_member", "Only members of the team can answer.");

    public static DomainException NotComing() =>
        DomainException.Conflict("match.player_not_coming", "Only players who said they are coming can be chosen.");

    public static DomainException NotListed() =>
        DomainException.Conflict("match.not_listed", "This match is not open to applications.");

    public static DomainException SuccessorNotManager() =>
        DomainException.Conflict("match.successor_not_manager", "The match can only be handed over to the captain or a deputy.");
}
