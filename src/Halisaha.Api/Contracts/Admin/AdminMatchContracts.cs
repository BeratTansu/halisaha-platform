using Halisaha.Application.Queries.Admin;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Contracts.Admin;

/// <summary>Maç satırı (Dilim 36b): <c>filled</c> kadro ve +1'ler, <c>state</c> istek anında hesaplanır.</summary>
public sealed record AdminMatchResponse(
    Guid Id, DateTimeOffset StartsAt, MatchType Type, MatchState State, int Capacity, int Filled, int VenueId, string VenueName, bool VenueIsActive,
    string DistrictName, Guid OrganizerId, string OrganizerName, bool RepeatsWeekly)
{
    public static AdminMatchResponse From(AdminMatchRow m, MatchState state, int filled) => new(
        m.Id, m.StartsAt, m.Type, state, m.Capacity, filled, m.VenueId, m.VenueName, m.VenueIsActive, m.DistrictName, m.OrganizerId,
        m.OrganizerName, m.RepeatsWeekly);
}

public sealed record AdminMatchListResponse(
    IReadOnlyList<AdminMatchResponse> Items, int Page, int PageSize, int Total, int UpcomingCount, int PastCount, int CancelledCount)
{
    public static AdminMatchListResponse From(AdminMatchList list) => new(
        [.. list.Items.Select(i => AdminMatchResponse.From(i.Match, i.State, i.Filled))],
        list.Page, list.PageSize, list.Total, list.UpcomingCount, list.PastCount, list.CancelledCount);
}

public sealed record AdminMatchPlayerResponse(Guid UserId, string FullName, bool IsOrganizer, bool IsDeleted, Attendance Attendance);

/// <summary>Salt okunur maç: kadro tam adla, telefonsuz; sohbet yok. <c>guests</c> +1'lerin adları (adsızsa <c>null</c>).</summary>
public sealed record AdminMatchDetailResponse(
    AdminMatchResponse Match, string? Description, int? PricePerPlayer, DateTimeOffset CreatedAt, DateTimeOffset? CancelledAt,
    DateTimeOffset? CompletedAt, int? ScoreA, int? ScoreB, int PendingRequests, IReadOnlyList<AdminMatchPlayerResponse> Players,
    IReadOnlyList<string?> Guests)
{
    public static AdminMatchDetailResponse From(AdminMatchDetailResult result)
    {
        var d = result.Detail;
        return new AdminMatchDetailResponse(
            AdminMatchResponse.From(d.Match, result.State, result.Filled), d.Description, d.PricePerPlayer, d.CreatedAt, d.CancelledAt, d.CompletedAt,
            d.ScoreA, d.ScoreB, d.PendingRequests,
            [.. d.Players.Select(p => new AdminMatchPlayerResponse(p.UserId, p.FullName, p.IsOrganizer, p.IsDeleted, p.Attendance))],
            d.Guests);
    }
}
