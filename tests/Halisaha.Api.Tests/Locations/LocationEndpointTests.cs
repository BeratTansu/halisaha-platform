using System.Globalization;
using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Locations;

/// <summary>
/// İl/ilçe listeleri uçtan uca (Dilim 12, kayıt ekranı): token'sız çalışır, gerçek seed verisiyle Türkçe sıralı,
/// olmayan il 404, tarayıcı önbelleğe alabilir.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LocationEndpointTests(ApiFixture fixture)
{
    private static readonly StringComparer Turkish = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: false);

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Provinces_WithoutAToken_Are200_AllSeeded_InTurkishOrder_AndCacheable()
    {
        var response = await _client.GetAsync("/api/locations/provinces");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(TimeSpan.FromDays(1), response.Headers.CacheControl?.MaxAge);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var first = json.RootElement[0];
        Assert.Equal(["id", "name"], first.EnumerateObject().Select(p => p.Name));

        var seeded = json.RootElement.EnumerateArray()
            .Where(p => p.GetProperty("id").GetInt32() <= 81)
            .Select(p => p.GetProperty("name").GetString()!)
            .ToList();
        Assert.Equal(81, seeded.Count);
        Assert.Equal(seeded.Order(Turkish), seeded);
        Assert.True(seeded.IndexOf("Çorum") < seeded.IndexOf("Denizli"), "Ç comes before D in Turkish");
        Assert.True(seeded.IndexOf("Isparta") < seeded.IndexOf("İstanbul"), "I comes before İ in Turkish");
    }

    [Fact]
    public async Task Districts_OfIstanbul_AreSorted_AndIncludeKadikoy()
    {
        var response = await _client.GetAsync("/api/locations/provinces/34/districts");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var names = json.RootElement.EnumerateArray().Select(d => d.GetProperty("name").GetString()!).ToList();
        Assert.Contains("Kadıköy", names);
        Assert.Equal(names.Order(Turkish), names);
    }

    [Fact]
    public async Task UnknownProvince_Is404ProvinceNotFound()
    {
        var response = await _client.GetAsync("/api/locations/provinces/999999/districts");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("location.province_not_found", json.RootElement.GetProperty("code").GetString());
    }
}
