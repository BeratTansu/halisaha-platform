using FluentValidation;
using Halisaha.Application.Queries.Admin;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Queries.Admin;

/// <summary>Dilim 36a: haftaların sınırı (Türkiye saati, Pazartesi), boş haftalar, sayfalama ve arama kelimeleri.</summary>
public class AdminQueryHandlerTests
{
    private readonly FakeAdminQueries _queries = new();

    [Theory]
    [InlineData("2026-12-24T17:00:00Z")] // Perşembe
    [InlineData("2026-12-20T21:00:00Z")] // Türkiye'de Pazartesi 00:00: yeni hafta başladı
    [InlineData("2026-12-27T20:59:59Z")] // Türkiye'de Pazar 23:59: hâlâ aynı hafta
    public async Task Overview_WeeksStartOnMonday_InTurkey(string now)
    {
        var overview = await Overview(now);

        Assert.Equal(8, overview.Weeks.Count);
        Assert.Equal(new DateOnly(2026, 11, 2), overview.Weeks[0].StartsOn);
        Assert.Equal(new DateOnly(2026, 12, 21), overview.Weeks[^1].StartsOn);
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 21, 0, 0, TimeSpan.Zero), _queries.FirstWeek);
    }

    [Fact]
    public async Task Overview_FillsTheEmptyWeeksWithZero()
    {
        _queries.Overview = FakeAdminQueries.Empty with { MatchWeeks = [new(7, 4)], MemberWeeks = [new(0, 2)] };

        var overview = await Overview("2026-12-24T17:00:00Z");

        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 4], overview.Weeks.Select(w => w.Matches));
        Assert.Equal([2, 0, 0, 0, 0, 0, 0, 0], overview.Weeks.Select(w => w.NewMembers));
    }

    [Theory]
    [InlineData(null, 15)]
    [InlineData(AdminVenueStatus.Active, 12)]
    [InlineData(AdminVenueStatus.Closed, 3)]
    public async Task Venues_TotalFollowsTheStatus_ButBothCountsAlwaysCome(AdminVenueStatus? status, int total)
    {
        var list = await Venues(new ListAdminVenuesQuery("  moda   arena ", 34, null, status, null, Page: 3, PageSize: 10));

        Assert.Equal((total, 12, 3), (list.Total, list.ActiveCount, list.ClosedCount));
        Assert.Equal((20, 10), (_queries.Filter!.Skip, _queries.Filter.Take));
        Assert.Equal(["moda", "arena"], _queries.Filter.Words);
    }

    [Theory]
    [InlineData(0, 25)]
    [InlineData(1001, 25)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Venues_PageOutOfRange_Is400(int page, int pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Venues(new ListAdminVenuesQuery(null, null, null, null, null, page, pageSize)));
        Assert.Null(_queries.Filter);
    }

    [Fact]
    public async Task Venue_Unknown_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new GetAdminVenueHandler(_queries, TimeProvider.System).HandleAsync(new GetAdminVenueQuery(9), CancellationToken.None));

        Assert.Equal("venue.not_found", exception.Code);
    }

    private Task<AdminOverview> Overview(string now) =>
        new GetAdminOverviewHandler(_queries, new FixedTimeProvider(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture)))
            .HandleAsync(new GetAdminOverviewQuery(), CancellationToken.None);

    private Task<AdminVenueList> Venues(ListAdminVenuesQuery query) =>
        new ListAdminVenuesHandler(new ListAdminVenuesQueryValidator(), _queries, TimeProvider.System).HandleAsync(query, CancellationToken.None);
}
