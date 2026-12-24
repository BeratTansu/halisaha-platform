using Halisaha.Application.Queries.Requests;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>{ invitationId, match: { id, startsAt, venueName, districtName, organizer, state, missingPlayers }, invitedAt, isWeekly }</c>.
/// <c>isWeekly</c> (Dilim 35): haftalık maçın "bu hafta var mısın?" sorusu.
/// <c>match</c> nesne: maç detayının alanları sonradan yanına eklenebilir.
/// </summary>
public sealed record MyInvitationResponse(Guid InvitationId, MyRequestMatchResponse Match, DateTimeOffset InvitedAt, bool IsWeekly)
{
    public static MyInvitationResponse From(MyRequestResult invitation) =>
        new(invitation.RequestId, MyRequestMatchResponse.From(invitation), invitation.SentAt, invitation.IsWeekly);
}

/// <summary>
/// <c>{ applicationId, match: { ... }, appliedAt }</c>: davetle aynı şekil, ters yön. Geri çekme:
/// <c>POST /api/matches/{matchId}/requests/{applicationId}/withdraw</c>.
/// </summary>
public sealed record MyApplicationResponse(Guid ApplicationId, MyRequestMatchResponse Match, DateTimeOffset AppliedAt)
{
    public static MyApplicationResponse From(MyRequestResult application) =>
        new(application.RequestId, MyRequestMatchResponse.From(application), application.SentAt);
}

public sealed record MyRequestMatchResponse(
    Guid Id, DateTimeOffset StartsAt, string VenueName, string DistrictName, string Organizer, MatchState State, int MissingPlayers)
{
    public static MyRequestMatchResponse From(MyRequestResult request) => new(
        request.MatchId, request.StartsAt, request.VenueName, request.DistrictName, request.OrganizerDisplayName, request.State,
        request.MissingPlayers);
}
