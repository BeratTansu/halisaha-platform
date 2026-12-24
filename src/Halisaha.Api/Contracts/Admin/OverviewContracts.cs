using Halisaha.Application.Queries.Admin;

namespace Halisaha.Api.Contracts.Admin;

/// <summary>
/// <c>GET /api/admin/overview</c> cevabı (Dilim 36a). Yalnızca toplamlar ve sahalar: kişi adı, Id'si ya da iletişim bilgisi yok.
/// </summary>
public sealed record AdminOverviewResponse(
    AdminAttentionResponse Attention,
    AdminMembersResponse Members,
    AdminMatchesResponse Matches,
    AdminVenueTotalsResponse Venues,
    IReadOnlyList<AdminWeekResponse> Weeks,
    IReadOnlyList<AdminBusyVenueResponse> BusyVenues,
    IReadOnlyList<AdminDistrictWithoutVenueResponse> DistrictsWithoutVenue)
{
    public static AdminOverviewResponse From(AdminOverview overview)
    {
        var t = overview.Totals;
        return new AdminOverviewResponse(
            new AdminAttentionResponse(t.OpenReports, t.OldestOpenReportAt, t.MatchesAtClosedVenues, t.PendingSuggestions),
            new AdminMembersResponse(t.Members, t.NewMembers, t.SuspendedMembers),
            new AdminMatchesResponse(t.UpcomingMatches, t.OpenSpots),
            new AdminVenueTotalsResponse(t.ActiveVenues, t.ClosedVenues),
            [.. overview.Weeks.Select(w => new AdminWeekResponse(w.StartsOn, w.Matches, w.NewMembers))],
            [.. t.BusyVenues.Select(v => new AdminBusyVenueResponse(v.VenueId, v.Name, v.DistrictName, v.Matches))],
            [.. t.DistrictsWithoutVenue.Select(d =>
                new AdminDistrictWithoutVenueResponse(d.DistrictId, d.DistrictName, d.ProvinceId, d.ProvinceName, d.Members))]);
    }
}

public sealed record AdminAttentionResponse(int OpenReports, DateTimeOffset? OldestOpenReportAt, int MatchesAtClosedVenues, int PendingSuggestions);

public sealed record AdminMembersResponse(int Active, int NewLast7Days, int Suspended);

public sealed record AdminMatchesResponse(int Upcoming, int OpenSpots);

public sealed record AdminVenueTotalsResponse(int Active, int Closed);

public sealed record AdminWeekResponse(DateOnly StartsOn, int Matches, int NewMembers);

public sealed record AdminBusyVenueResponse(int VenueId, string Name, string DistrictName, int Matches);

public sealed record AdminDistrictWithoutVenueResponse(int DistrictId, string DistrictName, int ProvinceId, string ProvinceName, int Members);

public sealed record OpenReportCountResponse(int Count);
