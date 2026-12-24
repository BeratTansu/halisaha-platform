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
}
