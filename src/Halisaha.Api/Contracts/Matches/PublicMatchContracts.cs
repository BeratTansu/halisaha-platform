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

/// <summary>
/// Misafirin gördüğü maç kartı. Girişli karttan ayrı tip: ona eklenen bir alan buraya sızamaz. Kişiye özel alan (<c>myStatus</c>,
/// <c>friends</c>) ve takımın adı yok; ad serbest metindir, içinde kişi adı olabilir (açıklama gibi).
/// </summary>
public sealed record PublicMatchSummaryResponse(
    Guid Id, MatchType Type, DateTimeOffset StartsAt, int Capacity, int TeamSize, int MissingPlayers, MatchVenueSummaryResponse Venue,
    double? DistanceKm, int? PricePerPlayer, Tempo? Tempo)
{
    public static PublicMatchSummaryResponse From(MatchSummaryResult match) => new(
        match.Id, match.Type, match.StartsAt, match.Capacity, MatchSizes.TeamSizeOf(match.Type, match.Capacity), match.MissingPlayers,
        new MatchVenueSummaryResponse(match.VenueId, match.VenueName, match.DistrictName), match.DistanceKm, match.PricePerPlayer, match.Tempo);
}

public sealed record PublicNearbyMatchesResponse(NearbyScope Scope, IReadOnlyList<PublicMatchSummaryResponse> Items);

/// <summary>Misafirin araması: <see cref="MatchSearchResponse"/> ile aynı biçim, kartlarda kişi bilgisi yok.</summary>
public sealed record PublicMatchSearchResponse(
    IReadOnlyList<PublicMatchSummaryResponse> Items, int Page, int PageSize, bool HasMore, IReadOnlyList<MatchDayCountResponse>? Days,
    PublicNearbyMatchesResponse? Nearby)
{
    public static PublicMatchSearchResponse From(MatchSearchResult result) => new(
        [.. result.Items.Select(PublicMatchSummaryResponse.From)],
        result.Page,
        result.PageSize,
        result.HasMore,
        result.Days is null ? null : [.. result.Days.Select(d => new MatchDayCountResponse(d.Date, d.Matches, d.MissingPlayers))],
        result.Nearby is { } nearby ? new PublicNearbyMatchesResponse(nearby.Scope, [.. nearby.Items.Select(PublicMatchSummaryResponse.From)]) : null);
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
