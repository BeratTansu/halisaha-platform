using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary><c>{ items, page, pageSize, hasMore }</c>, aramayla aynı sayfalama.</summary>
public sealed record MyMatchesResponse(IReadOnlyList<MyMatchItemResponse> Items, int Page, int PageSize, bool HasMore)
{
    public static MyMatchesResponse From(MyMatchesResult result) =>
        new([.. result.Items.Select(MyMatchItemResponse.From)], result.Page, result.PageSize, result.HasMore);
}

/// <summary>
/// <c>{ kind, match: { id, startsAt, venueName, districtName, organizer, state, missingPlayers, squad }, myAttendance, pendingApplications }</c>.
/// <c>kind</c>: Organizer, Player, MissedInvitation. <c>myAttendance</c> yalnızca kendi kaydım (G3), yalnızca geçmişte.
/// <c>pendingApplications</c> (Dilim 14): organizatörsem maçıma gelen, cevabımı bekleyen başvurular; Açık ve Dolu dışında 0.
/// </summary>
public sealed record MyMatchItemResponse(MyMatchKind Kind, MyMatchSummaryResponse Match, Attendance? MyAttendance, int PendingApplications)
{
    public static MyMatchItemResponse From(MyMatchResult item) => new(
        item.Kind,
        new MyMatchSummaryResponse(
            item.MatchId, item.StartsAt, item.VenueName, item.DistrictName, item.OrganizerDisplayName, item.State, item.MissingPlayers, item.Squad),
        item.MyAttendance,
        item.PendingApplications);
}

public sealed record MyMatchSummaryResponse(
    Guid Id, DateTimeOffset StartsAt, string VenueName, string DistrictName, string Organizer, MatchState State, int MissingPlayers,
    Application.Queries.Squads.SquadBadge? Squad);
