using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Saha yazma (<see cref="IVenueRepository"/> + UnitOfWork) ve okuma (<see cref="IVenueQueries"/>) gerçek
/// PostgreSQL'de, uygulamanın kendi DI'ıyla. Her test kendi ilçesini kurar; ilçe filtresi testleri birbirinden ayırır.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VenueDataAccessTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task Add_ThenCommit_PersistsTheVenue_WithADatabaseGeneratedId()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venue = new Venue("Arena Halısaha", "Moda Cd. 1", 40.98, 29.03, districtId);

        await InTransactionAsync((repository, _) => { repository.Add(venue); return Task.CompletedTask; });

        Assert.True(venue.Id > 0); // Id'yi veritabanı üretti (identity kolonu)
        await using var context = fixture.CreateContext();
        var stored = await context.Venues.AsNoTracking().SingleAsync(v => v.Id == venue.Id);
        Assert.Equal("Arena Halısaha", stored.Name);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task GetAsync_ReturnsATrackedVenue_SoChangesAreSavedOnCommit()
    {
        var venueId = await _graph.CreateVenueAsync(await _graph.CreateDistrictAsync());

        await InTransactionAsync(async (repository, ct) =>
        {
            var venue = await repository.GetAsync(venueId, ct);
            Assert.NotNull(venue);
            venue.Deactivate(); // ayrıca Update çağrılmıyor: izlenen entity'nin değişikliğini EF kendisi bulur
        });

        await using var context = fixture.CreateContext();
        Assert.False((await context.Venues.AsNoTracking().SingleAsync(v => v.Id == venueId)).IsActive);
    }

    [Fact]
    public async Task GetAsync_UnknownVenue_IsNull()
    {
        await InTransactionAsync(async (repository, ct) => Assert.Null(await repository.GetAsync(int.MaxValue, ct)));
    }

    [Fact]
    public async Task ListActive_InADistrict_ReturnsOnlyActiveVenues_OrderedByNameThenId()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var otherDistrictId = await _graph.CreateDistrictAsync();
        var zeytin = await AddVenueAsync("Zeytin Saha", districtId);
        var arena1 = await AddVenueAsync("Arena", districtId);
        var arena2 = await AddVenueAsync("Arena", districtId); // aynı ad: Id sırası belirler
        var closed = await AddVenueAsync("Bahçe", districtId, active: false);
        await AddVenueAsync("Başka İlçe", otherDistrictId);

        var venues = await QueryAsync(q => q.ListActiveAsync(districtId, CancellationToken.None));

        Assert.Equal([arena1, arena2, zeytin], venues.Select(v => v.Id));
        Assert.DoesNotContain(closed, venues.Select(v => v.Id));
    }

    [Fact]
    public async Task ListActive_WithoutDistrict_IncludesEveryDistrict_ButNoInactiveVenue()
    {
        var first = await AddVenueAsync("Birinci", await _graph.CreateDistrictAsync());
        var second = await AddVenueAsync("İkinci", await _graph.CreateDistrictAsync());
        var closed = await AddVenueAsync("Kapalı", await _graph.CreateDistrictAsync(), active: false);

        var ids = (await QueryAsync(q => q.ListActiveAsync(districtId: null, CancellationToken.None))).Select(v => v.Id).ToList();

        Assert.Contains(first, ids);
        Assert.Contains(second, ids);
        Assert.DoesNotContain(closed, ids);
    }

    [Fact]
    public async Task Get_ReturnsAnInactiveVenueToo_WithDistrictAndProvinceNames()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await AddVenueAsync("Eski Saha", districtId, active: false);

        var venue = await QueryAsync(q => q.GetAsync(venueId, CancellationToken.None));

        Assert.NotNull(venue);
        Assert.Equal(
            new VenueResult(venueId, "Eski Saha", "Test Adres", 41.0, 29.0, IsActive: false,
                new(districtId, $"Test İlçe {districtId}"), new(districtId - 1, $"Test İl {districtId - 1}")) { TeamSizes = venue.TeamSizes },
            venue);
        Assert.Empty(venue.TeamSizes);
    }

    [Fact]
    public async Task Get_UnknownVenue_IsNull()
    {
        Assert.Null(await QueryAsync(q => q.GetAsync(int.MaxValue, CancellationToken.None)));
    }

    [Fact]
    public async Task List_IsOneSqlCommand_WithTheFiltersInTheWhereClause()
    {
        var districtId = await _graph.CreateDistrictAsync();
        await AddVenueAsync("Arena", districtId);
        _commands.Clear();

        await QueryAsync(q => q.ListActiveAsync(districtId, CancellationToken.None));

        // Filtreler veritabanında: SQL'de WHERE var; sahalar belleğe çekilip orada süzülmüyor. İl/ilçe JOIN ile.
        var command = Assert.Single(_commands.Commands);
        Assert.Contains("WHERE", command);
        Assert.Contains("\"IsActive\"", command);
        Assert.Contains("\"DistrictId\" = @", command);
        Assert.Contains("JOIN \"Districts\"", command);
        Assert.Contains("ORDER BY", command);
    }

    // ---- yardımcılar ----

    private async Task<int> AddVenueAsync(string name, int districtId, bool active = true)
    {
        var venue = new Venue(name, "Test Adres", 41.0, 29.0, districtId);
        if (!active)
        {
            venue.Deactivate();
        }

        await using var context = fixture.CreateContext();
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return venue.Id;
    }

    private async Task InTransactionAsync(Func<IVenueRepository, CancellationToken, Task> work)
    {
        await using var scope = _services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IVenueRepository>();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(ct => work(repository, ct), CancellationToken.None);
    }

    private async Task<T> QueryAsync<T>(Func<IVenueQueries, Task<T>> query)
    {
        await using var scope = _services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<IVenueQueries>());
    }
}
