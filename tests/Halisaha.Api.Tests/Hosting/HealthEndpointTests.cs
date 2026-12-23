using System.Diagnostics;
using System.Net;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Hosting;

/// <summary><c>GET /health</c> (Dilim 28): girişsiz, tek kelime; veritabanı yoksa ya da hazır değilse 503.</summary>
[Collection(ApiCollection.Name)]
public sealed class HealthEndpointTests(ApiFixture fixture)
{
    [Fact]
    public async Task WithAMigratedDatabase_Is200_WithoutSigningIn_AndNeverCached()
    {
        // UseStaticWebAssets: uygulamanın index.html'i de yüklü. Eskiden /health oraya düşüp yanıltıcı bir 200 alıyordu.
        await using var factory = fixture.CreateFactory(builder => builder.UseStaticWebAssets());
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task WhenTheDatabaseIsDown_Is503_AndSaysNothingMore()
    {
        // 127.0.0.1:1 dinlenmiyor: bağlantı hemen reddedilir (kapalı PostgreSQL gibi).
        await using var factory = TestApp.Create("Host=127.0.0.1;Port=1;Database=halisaha;Username=gizli-kullanici");
        using var client = factory.CreateClient();
        var watch = Stopwatch.StartNew();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync()); // adres, kullanıcı adı, hata metni yok
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task WhenTheLocationsAreMissing_Is503() // şema var, seed çalışmamış: kayıt ekranında il yok
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<HalisahaDbContext>();
            await context.Districts.ExecuteDeleteAsync();
            await context.Provinces.ExecuteDeleteAsync();
        }

        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health")).StatusCode);
    }
}
