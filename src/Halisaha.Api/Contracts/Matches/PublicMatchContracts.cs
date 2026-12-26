using Halisaha.Api.Contracts.Venues;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Matches;

public sealed record PublicVenueResponse(
    string Name, string Address, string District, string Province, double Latitude, double Longitude, VenueFeaturesResponse Features);

/// <summary>Paylaşılan maçın girişsiz hâli (Dilim 37): kişi adı, kadro, açıklama ve telefon yok (testli).</summary>
public sealed record PublicMatchResponse(
    MatchType Type, MatchState State, DateTimeOffset StartsAt, int Capacity, int TeamSize, int MissingPlayers, int? PricePerPlayer,
    PublicVenueResponse Venue)
{
    public static PublicMatchResponse From(PublicMatchResult result)
    {
        var m = result.Match;
        return new PublicMatchResponse(
            m.Type, result.State, m.StartsAt, m.Capacity, MatchSizes.TeamSizeOf(m.Type, m.Capacity), result.MissingPlayers, m.PricePerPlayer,
            new PublicVenueResponse(
                m.VenueName, m.VenueAddress, m.DistrictName, m.ProvinceName, m.Latitude, m.Longitude,
                new VenueFeaturesResponse(m.Cover, m.TeamSizes, m.HasShower, m.HasParking)));
    }
}

/// <summary><c>PUT /api/matches/{id}</c> gövdesi (Dilim 38), tam güncelleme: gelmeyen açıklama ve ücret boşalır.</summary>
public sealed record EditMatchRequest(int VenueId, DateTimeOffset? StartsAt, string? Description = null, int? PricePerPlayer = null, Tempo? Tempo = null)
{
    public EditMatchCommand ToCommand(Guid actorId, Guid matchId) => new(actorId, matchId, VenueId, StartsAt, Description, PricePerPlayer, Tempo);

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"VenueId = {VenueId}, StartsAt = {StartsAt:O}, Description = ***");
        return true;
    }
}
