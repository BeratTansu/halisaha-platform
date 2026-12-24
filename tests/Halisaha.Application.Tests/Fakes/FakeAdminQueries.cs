using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Admin;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeAdminQueries : IAdminQueries
{
    public static readonly AdminOverviewResult Empty = new(0, null, 0, 0, 0, 0, 0, 0, 0, 0, [], [], [], []);

    public AdminOverviewResult Overview { get; set; } = Empty;
    public DateTimeOffset FirstWeek { get; private set; }
    public AdminVenueFilter? Filter { get; private set; }

    public Task<AdminOverviewResult> GetOverviewAsync(DateTimeOffset now, DateTimeOffset firstWeek, CancellationToken cancellationToken)
    {
        FirstWeek = firstWeek;
        return Task.FromResult(Overview);
    }

    public Task<int> CountOpenReportsAsync(CancellationToken cancellationToken) => Task.FromResult(3);

    public Task<AdminVenuePage> ListVenuesAsync(AdminVenueFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Filter = filter;
        return Task.FromResult(new AdminVenuePage([], ActiveCount: 12, ClosedCount: 3));
    }

    public Task<AdminVenueResult?> GetVenueAsync(int venueId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<AdminVenueResult?>(null);

    public AdminMemberFilter? MemberFilter { get; private set; }

    public Task<AdminMemberPage> ListMembersAsync(AdminMemberFilter filter, CancellationToken cancellationToken)
    {
        MemberFilter = filter;
        return Task.FromResult(new AdminMemberPage([], ActiveCount: 40, SuspendedCount: 2));
    }

    public Task<AdminMemberDetail?> GetMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<AdminMemberDetail?>(null);

    public AdminMatchFilter? MatchFilter { get; private set; }
    public List<AdminMatchRow> Matches { get; } = [];

    public Task<AdminMatchPage> ListMatchesAsync(AdminMatchFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        MatchFilter = filter;
        return Task.FromResult(new AdminMatchPage(Matches, UpcomingCount: 5, PastCount: 70, CancelledCount: 1));
    }

    public Task<AdminMatchDetail?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken) => Task.FromResult<AdminMatchDetail?>(null);
}
