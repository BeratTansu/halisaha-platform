using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// <see cref="IMatchQueries.SearchAsync"/> gerçek PostgreSQL'de: hangi maçların "katılınabilir" sayıldığı (sınırlarıyla),
/// Haversine mesafesi, sıralama, sayfalama ve tek SQL komutu. Konum testleri kendi bölgelerini okyanusta kurar
/// (diğer testlerin 41°K 29°D'deki sahalarından binlerce km uzakta), ilçe testleri kendi ilçesini.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchSearchTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const double KmPerDegreeOfLatitude = Math.PI * 6371.0 / 180; // ≈ 111,19 km

    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;
    private int _districtId;
    private Guid _organizerId;

    public async Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        _districtId = await _graph.CreateDistrictAsync();
        _organizerId = await _graph.CreatePlayerAsync(_districtId);
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    // ---- konum ----

    [Fact]
    public async Task Near_ReturnsOnlyMatchesInsideTheRadius_NearestFirst_WithTheirDistance()
    {
        var (lat, lon) = (-40.0, 100.0);
        var fiveKm = await AddMatchAtAsync(lat + 5 / KmPerDegreeOfLatitude, lon);
        var oneKm = await AddMatchAtAsync(lat + 1 / KmPerDegreeOfLatitude, lon);
        await AddMatchAtAsync(lat + 22 / KmPerDegreeOfLatitude, lon); // yarıçap dışı

        var rows = await SearchAsync(new NearPoint(lat, lon, RadiusKm: 10));

        Assert.Equal([oneKm, fiveKm], rows.Select(r => r.Id));
        Assert.Equal(1.0, rows[0].DistanceKm!.Value, precision: 3);
        Assert.Equal(5.0, rows[1].DistanceKm!.Value, precision: 3);
    }

    [Fact]
    public async Task Near_AtHighLatitude_ADueEastMatchJustInsideTheRadiusIsFound()
    {
        // 60. enlemde bir boylam derecesi ekvatordakinin yarısı kadar km. Kutunun boylam payı cos(enlem)'i hesaba
        // katmazsa doğudaki bu saha kutunun dışında kalır ve hiç bulunmaz.
        var (lat, lon) = (-60.0, 140.0);
        var inside = await AddMatchAtAsync(lat, lon + LongitudeDegreesFor(9.9, lat));
        await AddMatchAtAsync(lat, lon + LongitudeDegreesFor(10.1, lat));

        var rows = await SearchAsync(new NearPoint(lat, lon, RadiusKm: 10));

        Assert.Equal([inside], rows.Select(r => r.Id));
        Assert.Equal(9.9, rows[0].DistanceKm!.Value, precision: 3);
    }

    [Fact]
    public async Task Near_TheSameVenue_IsOrderedByStartTime()
    {
        var (lat, lon) = (-45.0, 80.0);
        var venueId = await AddVenueAsync(lat, lon);
        var later = await AddMatchAsync(venueId, startsIn: TimeSpan.FromDays(3));
        var sooner = await AddMatchAsync(venueId, startsIn: TimeSpan.FromDays(1));

        var rows = await SearchAsync(new NearPoint(lat, lon, RadiusKm: 1));

        Assert.Equal([sooner, later], rows.Select(r => r.Id));
        Assert.Equal(0, rows[0].DistanceKm);
    }

    // ---- hangi maç katılınabilir ----

    [Fact]
    public async Task OnlyJoinableMatchesAreFound_TheBoundaryOfEachRuleIncluded()
    {
        var venueId = await AddVenueAsync(41.0, 29.0);
        var oneFreeSpot = await AddMatchAsync(venueId, capacity: 4, external: 2);       // 4 - (2 + organizatör) = 1
        var full = await AddMatchAsync(venueId, capacity: 4, external: 3);              // 4 - (3 + 1) = 0
        var cancelled = await AddMatchAsync(venueId);
        await CancelAsync(cancelled);
        var onClosedVenue = await AddMatchAsync(await AddVenueAsync(41.0, 29.0, active: false));

        var rows = await SearchAsync(new InDistrict(_districtId));

        Assert.Equal([oneFreeSpot], rows.Select(r => r.Id));
        Assert.DoesNotContain(full, rows.Select(r => r.Id));
        Assert.DoesNotContain(onClosedVenue, rows.Select(r => r.Id));
        Assert.Equal((4, 2, 1), (rows[0].Capacity, rows[0].ExternalPlayerCount, rows[0].RosterCount));
    }

    [Fact]
    public async Task AMatch_DisappearsAtItsStartTime()
    {
        var matchId = await AddMatchAsync(await AddVenueAsync(41.0, 29.0));

        var tickBefore = await SearchAsync(new InDistrict(_districtId), now: TestClock.StartsAt - TimeSpan.FromTicks(10));
        var atKickOff = await SearchAsync(new InDistrict(_districtId), now: TestClock.StartsAt);

        Assert.Equal([matchId], tickBefore.Select(r => r.Id)); // Npgsql mikrosaniye saklar: 10 tik = 1 µs
        Assert.Empty(atKickOff);
    }

    // ---- ilçe, sıralama, sayfalama ----

    [Fact]
    public async Task InDistrict_OnlyThatDistrictsVenues_SoonestFirst_PagedInSql()
    {
        var venueId = await AddVenueAsync(41.0, 29.0);
        var third = await AddMatchAsync(venueId, startsIn: TimeSpan.FromDays(3));
        var first = await AddMatchAsync(venueId, startsIn: TimeSpan.FromDays(1));
        var second = await AddMatchAsync(venueId, startsIn: TimeSpan.FromDays(2));
        var otherDistrict = await _graph.CreateDistrictAsync();
        await _graph.CreateOpenMatchAsync(_organizerId, await _graph.CreateVenueAsync(otherDistrict));

        Assert.Equal([first, second, third], (await SearchAsync(new InDistrict(_districtId))).Select(r => r.Id));
        Assert.Equal([second], (await SearchAsync(new InDistrict(_districtId), skip: 1, take: 1)).Select(r => r.Id));
        Assert.All(await SearchAsync(new InDistrict(_districtId)), r => Assert.Null(r.DistanceKm));
    }

    [Fact]
    public async Task Search_IsOneSqlCommand_WithFilteringSortingAndPagingInIt_AndNoCoordinateInItsText()
    {
        await AddMatchAtAsync(-35.123456, 60.654321);
        _commands.Clear();

        await SearchAsync(new NearPoint(-35.123456, 60.654321, RadiusKm: 5), skip: 20, take: 21);

        var command = Assert.Single(_commands.Commands);
        Assert.Contains("asin(", command);   // mesafe veritabanında hesaplanıyor
        Assert.Contains("ORDER BY", command);
        Assert.Contains("LIMIT", command);
        Assert.Contains("OFFSET", command);
        // Koordinatlar SQL metnine gömülmez, parametre olarak gider; log'da değerleri "?" görünür.
        Assert.DoesNotContain("35.123456", command);
        Assert.DoesNotContain("60.654321", command);
    }

    // ---- yardımcılar ----

    /// <summary>Aynı enlemde, verilen km kadar doğudaki noktanın boylam farkı (Haversine'in tersi).</summary>
    private static double LongitudeDegreesFor(double km, double latitude) =>
        2 * Math.Asin(Math.Sin(km / (2 * 6371.0)) / Math.Cos(latitude * Math.PI / 180)) * 180 / Math.PI;

    private async Task<Guid> AddMatchAtAsync(double latitude, double longitude) =>
        await AddMatchAsync(await AddVenueAsync(latitude, longitude));

    private async Task<int> AddVenueAsync(double latitude, double longitude, bool active = true)
    {
        var venue = new Venue("Arama Saha", "Adres", latitude, longitude, _districtId);
        if (!active)
        {
            venue.Deactivate();
        }

        await using var context = fixture.CreateContext();
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return venue.Id;
    }

    private async Task<Guid> AddMatchAsync(int venueId, int capacity = 10, int external = 0, TimeSpan? startsIn = null)
    {
        var startsAt = startsIn is { } offset ? TestClock.Now + offset : TestClock.StartsAt;
        var match = Match.Create(_organizerId, venueId, MatchType.Mixed, startsAt, capacity, external, null, TestClock.Now);

        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        await context.SaveChangesAsync();
        return match.Id;
    }

    private async Task CancelAsync(Guid matchId)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        match.Cancel(_organizerId, TestClock.Now);
        await context.SaveChangesAsync();
    }

    private async Task<IReadOnlyList<MatchSearchRow>> SearchAsync(
        SearchArea area, DateTimeOffset? now = null, int skip = 0, int take = 50, Guid? viewerId = null)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMatchQueries>()
            .SearchAsync(new MatchSearchCriteria(area, now ?? TestClock.Now, skip, take, viewerId ?? Guid.NewGuid()), CancellationToken.None);
    }
}
