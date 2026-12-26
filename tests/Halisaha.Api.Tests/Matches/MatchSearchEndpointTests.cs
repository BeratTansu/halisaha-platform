using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// <c>POST /api/matches/search</c> uçtan uca: erişim, cevap sözleşmesi, profil ilçesine düşme, admin'in 400'ü ve
/// "arama konumu loglanmaz" (Güvenlik ve KVKK dokümanı, veri envanteri).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MatchSearchEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/matches/search";

    // Diğer testlerin sahalarından binlerce km uzak; bu noktanın çevresinde yalnızca bu dosyanın maçları var.
    private const double Latitude = -33.861234;
    private const double Longitude = 151.209876;

    private readonly HttpClient _client = fixture.Factory.CreateClient();
    private string _playerToken = null!;

    public async Task InitializeAsync() => (_, _playerToken) = await RegisterAsync(_client);

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Anonymous_Is401()
    {
        var response = await _client.PostAsJsonAsync(Url, new { districtId = fixture.SeededDistrictId });

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task NearALocation_FindsTheMatch_InTheAgreedShape()
    {
        var venueId = await AddVenueAsync(Latitude + 0.01, Longitude); // ~1,1 km kuzey
        var matchId = await CreateMatchAsync(_playerToken, venueId, DateTimeOffset.UtcNow.AddDays(2));
        var (_, mertToken) = await RegisterAsync(_client);

        var response = await PostAsync(_client, mertToken, new { latitude = Latitude, longitude = Longitude, radiusKm = 5 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(["days", "hasMore", "items", "nearby", "page", "pageSize"], Names(root));
        Assert.Equal((1, 20, false), (root.GetProperty("page").GetInt32(), root.GetProperty("pageSize").GetInt32(), root.GetProperty("hasMore").GetBoolean()));
        var item = root.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == matchId);
        Assert.Equal(["capacity", "distanceKm", "friends", "id", "missingPlayers", "myStatus", "pricePerPlayer", "squad", "startsAt", "teamSize", "tempo", "type", "venue"], Names(item));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("myStatus").ValueKind); // Mert'in bu maçla ilişkisi yok: rozet yok
        Assert.Equal(11, item.GetProperty("missingPlayers").GetInt32()); // 14 - (2 + organizatör)
        Assert.Equal(1.1, item.GetProperty("distanceKm").GetDouble());
        Assert.Equal(["district", "id", "name"], Names(item.GetProperty("venue")));
        Assert.Equal(venueId, item.GetProperty("venue").GetProperty("id").GetInt32());
    }

    /// <summary>Dilim 34: yazılan ücret detayda ve listede; adlı +1'lerle açılınca da (ayrı yol).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePrice_IsOnTheMatchAndInTheList(bool withGuests)
    {
        var venueId = await AddVenueAsync(Latitude + 0.02, Longitude);
        var created = await PostAsync(_client, _playerToken, new
        {
            venueId, type = "Mixed", startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize = 7, pricePerPlayer = 350,
            guests = withGuests ? new[] { new { name = "Eren" } } : null,
        }, "/api/matches");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetGuid();

        var response = await PostAsync(_client, _playerToken, new { latitude = Latitude, longitude = Longitude, pageSize = 50 });

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(350, json.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == id).GetProperty("pricePerPlayer").GetInt32());
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/matches/{id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _playerToken);
        using var detail = JsonDocument.Parse(await (await _client.SendAsync(request)).Content.ReadAsStringAsync());
        Assert.Equal(350, detail.RootElement.GetProperty("pricePerPlayer").GetInt32());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5001)]
    public async Task APriceOutOfRange_Is400(int price)
    {
        var venueId = await AddVenueAsync(Latitude + 0.02, Longitude);

        await AssertProblemAsync(
            await PostAsync(_client, _playerToken, new { venueId, type = "Mixed", startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize = 7, pricePerPlayer = price }, "/api/matches"),
            HttpStatusCode.BadRequest, "match.invalid_price");
    }

    [Fact]
    public async Task TheOrganizer_SeesTheirOwnMatch_MarkedAsOrganizer() // Dilim 13, karar 2B
    {
        var venueId = await AddVenueAsync(Latitude + 0.01, Longitude);
        var matchId = await CreateMatchAsync(_playerToken, venueId, DateTimeOffset.UtcNow.AddDays(2));

        var response = await PostAsync(_client, _playerToken, new { latitude = Latitude, longitude = Longitude, radiusKm = 5, pageSize = 50 });

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = json.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == matchId);
        Assert.Equal("Organizer", item.GetProperty("myStatus").GetString());
    }

    [Fact]
    public async Task WithoutAnArea_SearchesTheProfileDistrict_WithoutDistance()
    {
        // Kayıt, profil ilçesini SeededDistrictId yapar. Bu maç 30 dk sonra: ilçedeki en erken maç, ilk sayfada.
        var venueId = await AddVenueAsync(Latitude - 1, Longitude - 1);
        var matchId = await CreateMatchAsync(_playerToken, venueId, DateTimeOffset.UtcNow.AddMinutes(30));

        var response = await PostAsync(_client, _playerToken, new { pageSize = 50 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = json.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == matchId);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("distanceKm").ValueKind);
    }

    /// <summary>Dilim 34: gün çipleri ve yakın ilçeler; ilçede maç yok, 5 km ötedeki komşusunda var.</summary>
    [Fact]
    public async Task AQuietDistrict_BringsItsNeighbours_AndTheDayFiltersThemToo()
    {
        var (quiet, neighbour) = (await AddDistrictAsync(), await AddDistrictAsync());
        await AddVenueAsync(-52, 20, quiet);
        var venueId = await AddVenueAsync(-52.045, 20, neighbour);
        // Türkiye'de 3 gün sonra 20:00 (UTC 17:00).
        var startsAt = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(3).AddHours(17), TimeSpan.Zero);
        var matchId = await CreateMatchAsync(_playerToken, venueId, startsAt);
        var day = DateOnly.FromDateTime(startsAt.UtcDateTime);

        using var all = await SearchAsync(new { districtId = quiet });
        using var thatDay = await SearchAsync(new { districtId = quiet, day = day.ToString("yyyy-MM-dd") });
        using var nextDay = await SearchAsync(new { districtId = quiet, day = day.AddDays(1).ToString("yyyy-MM-dd") });
        using var there = await SearchAsync(new { districtId = neighbour, day = day.AddDays(1).ToString("yyyy-MM-dd") });

        Assert.Empty(all.RootElement.GetProperty("items").EnumerateArray());
        Assert.Empty(all.RootElement.GetProperty("days").EnumerateArray()); // çipler ilçenin sayıları, çevrenin değil
        var nearby = all.RootElement.GetProperty("nearby");
        Assert.Equal(["items", "scope"], Names(nearby));
        Assert.Equal("Near", nearby.GetProperty("scope").GetString());
        var item = Assert.Single(nearby.GetProperty("items").EnumerateArray());
        Assert.Equal((matchId, "Organizer"), (item.GetProperty("id").GetGuid(), item.GetProperty("myStatus").GetString()));
        Assert.Equal(JsonValueKind.Null, item.GetProperty("distanceKm").ValueKind);

        Assert.Single(thatDay.RootElement.GetProperty("nearby").GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, nextDay.RootElement.GetProperty("nearby").ValueKind);

        // Maçın ilçesinde, ertesi gün seçili: liste boş, çip yine o günü söyler.
        Assert.Empty(there.RootElement.GetProperty("items").EnumerateArray());
        var chip = Assert.Single(there.RootElement.GetProperty("days").EnumerateArray());
        Assert.Equal(["date", "matches", "missingPlayers"], Names(chip));
        Assert.Equal((day.ToString("yyyy-MM-dd"), 1, 11), (chip.GetProperty("date").GetString(), chip.GetProperty("matches").GetInt32(), chip.GetProperty("missingPlayers").GetInt32()));
    }

    [Fact]
    public async Task ADayInThePast_Is400_OnTheDay()
    {
        using var json = await AssertProblemAsync(
            await PostAsync(_client, _playerToken, new { day = "2020-01-01" }), HttpStatusCode.BadRequest, "validation.failed");

        Assert.Equal(["day"], Names(json.RootElement.GetProperty("errors")));
    }

    [Fact]
    public async Task UserWithoutProfile_AndNoArea_Is400()
    {
        // Admin gibi profilsiz kullanıcı: profil silinince geriye düşülecek ilçe kalmaz.
        var (userId, token) = await RegisterAsync(_client);
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == userId).ExecuteDeleteAsync());

        await AssertProblemAsync(await PostAsync(_client, token, new { }), HttpStatusCode.BadRequest, "match.search_area_required");
    }

    [Fact]
    public async Task HalfALocation_Is400_OnTheMissingField()
    {
        using var json = await AssertProblemAsync(
            await PostAsync(_client, _playerToken, new { latitude = Latitude }), HttpStatusCode.BadRequest, "validation.failed");

        Assert.Equal(["longitude"], Names(json.RootElement.GetProperty("errors")));
    }

    [Fact]
    public async Task TheSearchLocation_NeverReachesAnyLog_EvenAtTheMostDetailedLevel()
    {
        var logs = new ListLoggerProvider();
        await using var factory = fixture.CreateFactory(builder => builder.ConfigureLogging(logging =>
        {
            // SetMinimumLevel yetmez: appsettings'teki kategori seviyeleri (EF komutları Warning) onu ezer.
            logging.AddFilter<ListLoggerProvider>(category: null, LogLevel.Trace);
            logging.AddProvider(logs);
        }));
        using var client = factory.CreateClient();
        var (_, token) = await RegisterAsync(client); // token bu factory'nin anahtarıyla

        var ok = await PostAsync(client, token, new { latitude = Latitude, longitude = Longitude });
        var rejected = await PostAsync(client, token, new { latitude = Latitude, longitude = Longitude, districtId = 1 });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.BadRequest), (ok.StatusCode, rejected.StatusCode));
        Assert.NotEmpty(logs.Entries); // log gerçekten toplandı (boş liste sahte bir geçiş olurdu)
        foreach (var fragment in new[] { "33.861", "33,861", "151.209", "151,209" })
        {
            Assert.DoesNotContain(logs.Entries, e => e.Message.Contains(fragment) || e.State.Contains(fragment));
        }

        // SQL'e ham koordinat değil türetilmiş değerler gider (radyan, kutu sınırları); onlardan da konum geri
        // hesaplanır. Bu yüzden EF komut loglarında hiçbir parametrenin değeri görünmemeli: hepsi '?'.
        var commands = logs.Entries.Where(e => e.Category == "Microsoft.EntityFrameworkCore.Database.Command").ToList();
        Assert.Contains(commands, e => e.Message.Contains("@latitudeRadians"));
        Assert.All(commands, e => Assert.DoesNotMatch(@"@\w+='[^?]", e.Message));
    }

    // ---- yardımcılar ----

    private async Task<JsonDocument> SearchAsync(object body)
    {
        var response = await PostAsync(_client, _playerToken, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private Task<int> AddDistrictAsync() => fixture.QueryAsync(async context =>
    {
        var id = await context.Districts.MaxAsync(d => d.Id) + 1;
        var province = await context.Provinces.Select(p => p.Id).FirstAsync();
        context.Districts.Add(new District(id, province, $"İlçe {id}"));
        await context.SaveChangesAsync();
        return id;
    });

    private Task<int> AddVenueAsync(double latitude, double longitude, int? districtId = null) => fixture.QueryAsync(async context =>
    {
        var venue = new Venue($"Arama {Guid.NewGuid():N}", "Adres", latitude, longitude, districtId ?? fixture.SeededDistrictId);
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return venue.Id;
    });

    private async Task<Guid> CreateMatchAsync(string token, int venueId, DateTimeOffset startsAt)
    {
        var response = await PostAsync(_client, token, new { venueId, type = "Mixed", startsAt, teamSize = 7, externalPlayerCount = 2 }, "/api/matches");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<(Guid UserId, string Token)> RegisterAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName = "Mert",
            lastName = "Kaya",
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string token, object body, string url = Url)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        return json;
    }

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name).Order()];
}
