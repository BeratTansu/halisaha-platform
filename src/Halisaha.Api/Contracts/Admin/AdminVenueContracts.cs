using Halisaha.Api.Contracts.Me;
using Halisaha.Api.Contracts.Venues;
using Halisaha.Application.Queries.Admin;

namespace Halisaha.Api.Contracts.Admin;

/// <summary>Yönetici tablosunun bir satırı: <c>/api/venues</c>'taki alanlar ve sahanın maçları.</summary>
public sealed record AdminVenueResponse(
    int Id,
    string Name,
    string Address,
    double Latitude,
    double Longitude,
    bool IsActive,
    LocationResponse District,
    LocationResponse Province,
    int UpcomingMatches,
    int WeeklySeries,
    int TotalMatches,
    string? Phone,
    VenueFeaturesResponse Features)
{
    public static AdminVenueResponse From(AdminVenueResult row) => new(
        row.Venue.Id,
        row.Venue.Name,
        row.Venue.Address,
        row.Venue.Latitude,
        row.Venue.Longitude,
        row.Venue.IsActive,
        new LocationResponse(row.Venue.District.Id, row.Venue.District.Name),
        new LocationResponse(row.Venue.Province.Id, row.Venue.Province.Name),
        row.UpcomingMatches,
        row.WeeklySeries,
        row.TotalMatches,
        row.Venue.Phone,
        VenueFeaturesResponse.From(row.Venue));
}

public sealed record AdminVenueListResponse(
    IReadOnlyList<AdminVenueResponse> Items, int Page, int PageSize, int Total, int ActiveCount, int ClosedCount)
{
    public static AdminVenueListResponse From(AdminVenueList list) =>
        new([.. list.Items.Select(AdminVenueResponse.From)], list.Page, list.PageSize, list.Total, list.ActiveCount, list.ClosedCount);
}
