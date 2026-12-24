using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Admin;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Yönetici panelinin sorguları (Dilim 36a) gerçek PostgreSQL'de. Veritabanı öteki testlerle ortak: saat 2031'de, böylece maç
/// sayıları yalnızca bu testin maçları; zamana bağlı olmayan toplamlar önce/sonra farkıyla.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdminQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging());
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    // ---- Sahalar ----

    [Theory]
    [InlineData("ISPARTA", true)] // I, ı ve i aynı
    [InlineData("ısparta", true)]
    [InlineData("isparta", true)]
    [InlineData("cagdas", true)] // Türkçe harf yazmadan
    [InlineData("ÇAĞDAŞ", true)]
    [InlineData("spor cagdas", true)] // sıra önemsiz, biri adresten
    [InlineData("çağdaş bodrum", false)] // her kelime geçmeli
    [InlineData("%", false)] // LIKE joker'i değil, düz metin
    [InlineData("_", false)]
    public async Task Venues_SearchIgnoresCaseAndTurkishLetters(string search, bool found)
    {
        var district = await _graph.CreateDistrictAsync();
        var id = await AddVenueAsync("Çağdaş Halısaha", district, "Isparta Yolu, Spor Sk. 4");

        var page = await ListAsync(district, search);

        Assert.Equal(found ? [id] : [], page.Items.Select(v => v.Venue.Id));
    }

    [Fact]
    public async Task Venues_SearchAlsoLooksAtTheDistrictName()
    {
        var district = await _graph.CreateDistrictAsync();
        var id = await AddVenueAsync("Arena", district);

        Assert.Equal([id], (await ListAsync(district: null, $"ilce {district}")).Items.Select(v => v.Venue.Id));
    }

    [Fact]
    public async Task Venues_ListClosedOnesToo_AndCountsIgnoreTheStatusFilter()
    {
        var district = await _graph.CreateDistrictAsync();
        var b = await AddVenueAsync("B", district);
        var a = await AddVenueAsync("A", district);
        var c = await AddVenueAsync("C", district, active: false);

        Assert.Equal([a, b, c], (await ListAsync(district)).Items.Select(v => v.Venue.Id));
        var closed = await ListAsync(district, status: AdminVenueStatus.Closed);
        Assert.Equal([c], closed.Items.Select(v => v.Venue.Id));
        Assert.Equal((2, 1), (closed.ActiveCount, closed.ClosedCount));
        Assert.Equal([a, b], (await ListAsync(district, status: AdminVenueStatus.Active)).Items.Select(v => v.Venue.Id));
        Assert.Equal([b], (await ListAsync(district, skip: 1, take: 1)).Items.Select(v => v.Venue.Id));
    }

    [Fact]
    public async Task Venues_ProvinceFilter_KeepsOthersOut()
    {
        var district = await _graph.CreateDistrictAsync();
        var id = await AddVenueAsync("Arena", district);
        await AddVenueAsync("Arena", await _graph.CreateDistrictAsync());

        var page = await QueryAsync(q => q.ListVenuesAsync(
            new AdminVenueFilter([], district - 1, null, null, AdminVenueSort.Name, 0, 100), TestClock.Now, CancellationToken.None));

        Assert.Equal([id], page.Items.Select(v => v.Venue.Id)); // GraphBuilder ilçenin ilini bir önceki Id'yle açar
    }

    [Fact]
    public async Task Venue_CountsUpcomingWeeklyAndAllMatches_CancelledOnesOut()
    {
        var now = new DateTimeOffset(2031, 3, 5, 12, 0, 0, TimeSpan.Zero);
        var district = await _graph.CreateDistrictAsync();
        var organizer = await _graph.CreatePlayerAsync(district);
        var quiet = await AddVenueAsync("A sakin", district);
        var busy = await AddVenueAsync("B dolu", district);
        await AddMatchAsync(organizer, busy, now.AddDays(1));
        await AddMatchAsync(organizer, busy, now.AddDays(2), m => m.SetRepeatsWeekly(organizer, true, now));
        await AddMatchAsync(organizer, busy, now.AddDays(3), m => m.Cancel(organizer, now));
        await AddMatchAsync(organizer, busy, now.AddDays(-3));

        var row = await QueryAsync(q => q.GetVenueAsync(busy, now, CancellationToken.None));

        Assert.Equal((2, 1, 3), (row!.UpcomingMatches, row.WeeklySeries, row.TotalMatches));
        var sorted = await QueryAsync(q => q.ListVenuesAsync(
            new AdminVenueFilter([], null, district, null, AdminVenueSort.UpcomingMatches, 0, 10), now, CancellationToken.None));
        Assert.Equal([busy, quiet], sorted.Items.Select(v => v.Venue.Id));
        Assert.Null(await QueryAsync(q => q.GetVenueAsync(int.MaxValue, now, CancellationToken.None)));
    }

    // ---- Özet ----

    [Fact]
    public async Task Overview_CountsMatchesByWeek_AndTheBusyVenues()
    {
        // Pazartesi 6 Ocak 2031 00:00 Türkiye = Pazar 21:00 UTC; sekizinci hafta 24 Şubat'ta başlar.
        var firstWeek = new DateTimeOffset(2031, 1, 5, 21, 0, 0, TimeSpan.Zero);
        var now = new DateTimeOffset(2031, 2, 26, 12, 0, 0, TimeSpan.Zero);
        var district = await _graph.CreateDistrictAsync();
        var organizer = await _graph.CreatePlayerAsync(district);
        var arena = await AddVenueAsync("Arena", district);
        var closed = await AddVenueAsync("Kapanan", district);
        await AddMatchAsync(organizer, arena, firstWeek);                               // hafta 0'ın ilk anı
        await AddMatchAsync(organizer, arena, firstWeek.AddDays(7).AddMinutes(-30));    // hafta 0'ın sonu
        await AddMatchAsync(organizer, arena, firstWeek.AddDays(7));                    // hafta 1'in ilk anı
        await AddMatchAsync(organizer, arena, firstWeek.AddMinutes(-30));               // grafikten önce
        await AddMatchAsync(organizer, arena, now.AddDays(-1));
        await AddMatchAsync(organizer, arena, now.AddDays(-2), m => m.Cancel(organizer, now.AddDays(-5)));
        await AddMatchAsync(organizer, closed, now.AddDays(1));                         // 10 kişilik, bir kişi var: 9 boş yer
        await using (var context = fixture.CreateContext())
        {
            (await context.Venues.SingleAsync(v => v.Id == closed)).Deactivate();
            await context.SaveChangesAsync();
        }

        var overview = await QueryAsync(q => q.GetOverviewAsync(now, firstWeek, CancellationToken.None));

        Assert.Equal([(0, 2), (1, 1), (7, 2)], overview.MatchWeeks.OrderBy(w => w.Index).Select(w => (w.Index, w.Count)));
        Assert.Equal(new AdminBusyVenue(arena, "Arena", $"Test İlçe {district}", 1), Assert.Single(overview.BusyVenues));
        Assert.Equal((1, 9, 1), (overview.UpcomingMatches, overview.OpenSpots, overview.MatchesAtClosedVenues));
    }

    [Fact]
    public async Task Overview_CountsMembers_WithoutDeletedOnesAndAdmins()
    {
        var now = new DateTimeOffset(2032, 2, 26, 12, 0, 0, TimeSpan.Zero);
        var before = await OverviewAsync(now);
        var district = await _graph.CreateDistrictAsync();
        var active = await _graph.CreatePlayerAsync(district);
        var suspended = await _graph.CreatePlayerAsync(district);
        var deleted = await _graph.CreatePlayerAsync(district);
        var admin = await _graph.CreatePlayerAsync(district);
        await using (var context = fixture.CreateContext())
        {
            await context.Users.Where(u => new[] { active, suspended, deleted, admin }.Contains(u.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, now.AddDays(-1)));
            await context.PlayerProfiles.Where(p => p.UserId == suspended).ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, now));
            await context.PlayerProfiles.Where(p => p.UserId == deleted).ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedAt, now));
            await context.PlayerProfiles.Where(p => p.UserId == admin).ExecuteDeleteAsync();
        }

        var after = await OverviewAsync(now);

        Assert.Equal(1, after.Members - before.Members);
        Assert.Equal(1, after.SuspendedMembers - before.SuspendedMembers);
        Assert.Equal(2, after.NewMembers); // etkin ve askıdaki
        Assert.Equal(2, Assert.Single(after.MemberWeeks).Count);
    }

    [Fact]
    public async Task Overview_ListsDistrictsWithPlayersButNoOpenVenue()
    {
        var served = await _graph.CreateDistrictAsync();
        var onlyClosed = await _graph.CreateDistrictAsync();
        await AddVenueAsync("Açık", served);
        await AddVenueAsync("Kapalı", onlyClosed, active: false);
        for (var i = 0; i < 60; i++) // öteki testlerin ilçelerini ilk beşin altına iter
        {
            await _graph.CreatePlayerAsync(i % 2 == 0 ? served : onlyClosed);
        }

        var districts = (await OverviewAsync(TestClock.Now)).DistrictsWithoutVenue;

        Assert.Equal(new AdminDistrictWithoutVenue(onlyClosed, $"Test İlçe {onlyClosed}", onlyClosed - 1, $"Test İl {onlyClosed - 1}", 30), districts[0]);
        Assert.DoesNotContain(served, districts.Select(d => d.DistrictId));
        Assert.True(districts.Count <= GetAdminOverviewHandler.MaxListed);
    }

    // ---- yardımcılar ----

    private async Task<int> AddVenueAsync(string name, int districtId, string address = "Test Adres", bool active = true)
    {
        var venue = new Venue(name, address, 41.0, 29.0, districtId);
        if (!active)
        {
            venue.Deactivate();
        }

        await using var context = fixture.CreateContext();
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return venue.Id;
    }

    private async Task AddMatchAsync(Guid organizer, int venueId, DateTimeOffset startsAt, Action<Match>? change = null)
    {
        var match = Match.Create(
            organizer, venueId, MatchType.Mixed, startsAt, capacity: 10, externalPlayerCount: 0, description: null, startsAt.AddDays(-7));
        change?.Invoke(match);
        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        await context.SaveChangesAsync();
    }

    private Task<AdminVenuePage> ListAsync(
        int? district, string search = "", AdminVenueStatus? status = null, int skip = 0, int take = 100) =>
        QueryAsync(q => q.ListVenuesAsync(
            new AdminVenueFilter(search.Split(' ', StringSplitOptions.RemoveEmptyEntries), null, district, status, AdminVenueSort.Name, skip, take),
            TestClock.Now, CancellationToken.None));

    private Task<AdminOverviewResult> OverviewAsync(DateTimeOffset now) =>
        QueryAsync(q => q.GetOverviewAsync(now, now.AddDays(-55), CancellationToken.None));

    private async Task<T> QueryAsync<T>(Func<IAdminQueries, Task<T>> query)
    {
        await using var scope = _services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<IAdminQueries>());
    }
}
