using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Persistence;

[Collection(PostgresCollection.Name)]
public sealed class LocationQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task DistrictExists_ReflectsTheDatabase()
    {
        var existing = await _graph.CreateDistrictAsync();
        var missing = fixture.NextLocationId();

        await using var scope = _services.CreateAsyncScope();
        var locations = scope.ServiceProvider.GetRequiredService<ILocationQueries>();

        Assert.True(await locations.DistrictExistsAsync(existing, CancellationToken.None));
        Assert.False(await locations.DistrictExistsAsync(missing, CancellationToken.None));
    }

    [Fact]
    public async Task ListDistricts_ReturnsOnlyThatProvincesDistricts_AndNullForAMissingProvince()
    {
        var provinceId = fixture.NextLocationId();
        var otherProvinceId = fixture.NextLocationId();
        await using (var context = fixture.CreateContext())
        {
            context.Provinces.Add(new Province(provinceId, $"Test İl {provinceId}"));
            context.Provinces.Add(new Province(otherProvinceId, $"Test İl {otherProvinceId}"));
            context.Districts.Add(new District(fixture.NextLocationId(), provinceId, "Kadıköy Test"));
            context.Districts.Add(new District(fixture.NextLocationId(), provinceId, "Üsküdar Test"));
            context.Districts.Add(new District(fixture.NextLocationId(), otherProvinceId, "Başka"));
            await context.SaveChangesAsync();
        }

        await using var scope = _services.CreateAsyncScope();
        var locations = scope.ServiceProvider.GetRequiredService<ILocationQueries>();

        var districts = await locations.ListDistrictsAsync(provinceId, CancellationToken.None);
        Assert.Equal(["Kadıköy Test", "Üsküdar Test"], districts!.Select(d => d.Name).Order());
        Assert.Null(await locations.ListDistrictsAsync(fixture.NextLocationId(), CancellationToken.None));
    }

    [Fact]
    public async Task ListProvinces_IncludesTheSeeded81()
    {
        await using var scope = _services.CreateAsyncScope();
        var provinces = await scope.ServiceProvider.GetRequiredService<ILocationQueries>().ListProvincesAsync(CancellationToken.None);

        // Paylaşılan veritabanında testlerin eklediği iller de var; seed'in 81'i (Id 1–81) eksiksiz.
        Assert.Equal(81, provinces.Count(p => p.Id is >= 1 and <= 81));
        Assert.Contains(provinces, p => p.Id == 34 && p.Name == "İstanbul");
    }
}
