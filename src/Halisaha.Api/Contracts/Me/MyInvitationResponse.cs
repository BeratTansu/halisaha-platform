using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>{ invitationId, match: { id, startsAt, venueName, districtName, organizer, state, missingPlayers }, invitedAt }</c>.
/// <c>match</c> nesne: maç detayının alanları sonradan yanına eklenebilir.
/// </summary>
public sealed record MyInvitationResponse(Guid InvitationId, InvitedMatchResponse Match, DateTimeOffset InvitedAt)
{
    public static MyInvitationResponse From(MyInvitationResult invitation) => new(
        invitation.InvitationId,
        new InvitedMatchResponse(
            invitation.MatchId, invitation.StartsAt, invitation.VenueName, invitation.DistrictName,
            invitation.OrganizerDisplayName, invitation.State, invitation.MissingPlayers),
        invitation.InvitedAt);
}

public sealed record InvitedMatchResponse(
    Guid Id, DateTimeOffset StartsAt, string VenueName, string DistrictName, string Organizer, MatchState State, int MissingPlayers);
