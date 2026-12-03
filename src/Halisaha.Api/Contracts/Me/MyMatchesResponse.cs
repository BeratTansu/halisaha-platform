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
/// <c>{ kind, match: { id, startsAt, venueName, districtName, organizer, state, missingPlayers }, myAttendance }</c>.
/// <c>kind</c>: Organizer, Player, MissedInvitation. <c>myAttendance</c> yalnızca kendi kaydım (G3), yalnızca geçmişte.
/// </summary>
public sealed record MyMatchItemResponse(MyMatchKind Kind, MyMatchSummaryResponse Match, Attendance? MyAttendance)
{
    public static MyMatchItemResponse From(MyMatchResult item) => new(
        item.Kind,
        new MyMatchSummaryResponse(
            item.MatchId, item.StartsAt, item.VenueName, item.DistrictName, item.OrganizerDisplayName, item.State, item.MissingPlayers),
        item.MyAttendance);
}

public sealed record MyMatchSummaryResponse(
    Guid Id, DateTimeOffset StartsAt, string VenueName, string DistrictName, string Organizer, MatchState State, int MissingPlayers);
