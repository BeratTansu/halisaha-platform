using Halisaha.Api.Contracts.Venues;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

/// <summary>
/// Maç detayı: <c>{ id, type, state, startsAt, capacity, missingPlayers, description, organizer: { displayName },
/// venue: { ...saha cevabı } }</c>. <c>startsAt</c> UTC'dir (<c>+00:00</c>); yerel saate istemci çevirir. <c>state</c>
/// saklanmaz, istek anında hesaplanır: Open, Full, Started, WithoutResult, Completed, Cancelled.
/// </summary>
public sealed record MatchResponse(
    Guid Id,
    MatchType Type,
    MatchState State,
    DateTimeOffset StartsAt,
    int Capacity,
    int MissingPlayers,
    string? Description,
    OrganizerResponse Organizer,
    VenueResponse Venue)
{
    public static MatchResponse From(MatchDetailResult match) => new(
        match.Id,
        match.Type,
        match.State,
        match.StartsAt,
        match.Capacity,
        match.MissingPlayers,
        match.Description,
        new OrganizerResponse(match.OrganizerDisplayName),
        VenueResponse.From(match.Venue));
}

/// <summary>
/// Organizatör yalnızca "Ahmet Y." (G1). Id, e-posta ve telefon yok: tanımadığın birinin maçına bakarken onun kim
/// olduğunu tam bilmen gerekmez. Nesne olarak duruyor ki ileride alan eklemek cevabı kırmasın.
/// </summary>
public sealed record OrganizerResponse(string DisplayName);
