using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Sana uygun maçlar uçtan uca (Dilim 20): gerçek SQL filtresi (il, katılınabilir, ilişki yok), puan ve gerekçe. Paylaşılan
/// veritabanında başka testlerin maçları seed ilçesinde: bu testler her biri kendi ilinde çalışır.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MatchSuggestionsEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/me/match-suggestions";
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Anonymous_Is401() =>
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", Url, token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");

    [Fact]
    public async Task AhmetTheKeeper_SeesTheKeeperlessMatchFirst_WithReasons_AndNotHisOwnOrForeignOrRelatedMatches()
    {
        var (home, neighbour, foreign) = await DistrictsAsync(provinceIndex: 1);
        var ahmet = await RegisterInAsync("Ahmet", home, "Goalkeeper");
        var mert = await RegisterInAsync("Mert", home, "Forward");
        var emre = await RegisterInAsync("Emre", home, "Goalkeeper");

        var keeperless = await CreateMatchInAsync(mert.Token, home, hoursFromNow: 3);
        var withKeeper = await CreateMatchInAsync(emre.Token, home, hoursFromNow: 2);
        // Dilim 27: karma maçın iki kalesi var; ikinci kaleci de gelince kaleci açığı kapanır.
        var deniz = await RegisterInAsync("Deniz", home, "Goalkeeper");
        await _scene.JoinAsync(withKeeper, emre.Token, deniz.Token);
        var nextDoor = await CreateMatchInAsync(mert.Token, neighbour, hoursFromNow: 4);
        var abroad = await CreateMatchInAsync(mert.Token, foreign, hoursFromNow: 2);
        var own = await CreateMatchInAsync(ahmet.Token, home, hoursFromNow: 2);
        var applied = await CreateMatchInAsync(emre.Token, home, hoursFromNow: 2);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{applied}/applications", ahmet.Token)).StatusCode);

        using var json = await ReadOk(await _scene.SendAsync("GET", Url, ahmet.Token));
        var items = json.RootElement.EnumerateArray().ToList();

        Assert.Equal([keeperless, withKeeper, nextDoor], items.Select(i => i.GetProperty("match").GetProperty("id").GetGuid()));
        Assert.Equal(["SameDistrict", "GoalkeeperNeeded"], Reasons(items[0]));
        Assert.Equal(["SameDistrict", "SimilarLevel"], Reasons(items[1]));
        Assert.Equal(["GoalkeeperNeeded", "SimilarLevel"], Reasons(items[2]));
        Assert.DoesNotContain(items, i => new[] { abroad, own, applied }.Contains(i.GetProperty("match").GetProperty("id").GetGuid()));

        // Biçim: arama satırının aynısı + gerekçe; puan yok.
        Assert.Equal(["match", "reasons"], items[0].EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(
            ["capacity", "distanceKm", "friends", "id", "missingPlayers", "myStatus", "pricePerPlayer", "squad", "startsAt", "teamSize", "tempo", "type", "venue"],
            items[0].GetProperty("match").EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task FullCancelledAndStartedMatches_AreNotSuggested()
    {
        var (home, _, _) = await DistrictsAsync(provinceIndex: 2);
        var ahmet = await RegisterInAsync("Ahmet", home, "Goalkeeper");
        var mert = await RegisterInAsync("Mert", home, "Forward");

        // 2'ye 2, Mert + 3 kişi: dolu.
        await CreateMatchInAsync(mert.Token, home, hoursFromNow: 2, teamSize: 2, external: 3);
        var cancelled = await CreateMatchInAsync(mert.Token, home, hoursFromNow: 2);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{cancelled}/cancel", mert.Token)).StatusCode);
        await CreateMatchInAsync(mert.Token, home, hoursFromNow: 1);
        var open = await CreateMatchInAsync(mert.Token, home, hoursFromNow: 3);

        _scene.Clock.Advance(TimeSpan.FromMinutes(90)); // bir saat sonrakinin başladı

        using var json = await ReadOk(await _scene.SendAsync("GET", Url, ahmet.Token));

        Assert.Equal([open], json.RootElement.EnumerateArray().Select(i => i.GetProperty("match").GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task AnAdminWithoutAProfile_GetsAnEmptyList()
    {
        var admin = await RegisterInAsync("Admin", fixture.SeededDistrictId, "Forward");
        await _scene.QueryAsync(async context =>
        {
            await context.PlayerProfiles.Where(p => p.UserId == admin.UserId).ExecuteDeleteAsync();
            return 0;
        });

        using var json = await ReadOk(await _scene.SendAsync("GET", Url, admin.Token));

        Assert.Empty(json.RootElement.EnumerateArray());
    }

    private static string[] Reasons(JsonElement item) => [.. item.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()!)];

    /// <summary>Seed'deki bir il (sondan <paramref name="provinceIndex"/>.), iki ilçesi ve başka bir ilden bir ilçe.</summary>
    private Task<(int Home, int Neighbour, int Foreign)> DistrictsAsync(int provinceIndex) => _scene.QueryAsync(async context =>
    {
        var provinces = await context.Districts
            .GroupBy(d => d.ProvinceId)
            .Where(g => g.Count() >= 2)
            .OrderByDescending(g => g.Key)
            .Select(g => g.Key)
            .Take(provinceIndex + 1)
            .ToListAsync();
        var province = provinces[provinceIndex - 1];
        var other = provinces[provinceIndex];
        var districts = await context.Districts.Where(d => d.ProvinceId == province).OrderBy(d => d.Id).Select(d => d.Id).Take(2).ToListAsync();
        var foreign = await context.Districts.Where(d => d.ProvinceId == other).OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
        return (districts[0], districts[1], foreign);
    });

    private async Task<(Guid UserId, string Token)> RegisterInAsync(string firstName, int districtId, string position)
    {
        var response = await _scene.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName,
            lastName = "Test",
            preferredPosition = position,
            skillLevel = 3,
            preferredDistrictId = districtId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private async Task<Guid> CreateMatchInAsync(string organizerToken, int districtId, int hoursFromNow, int teamSize = 7, int external = 0)
    {
        var venueId = await _scene.QueryAsync(async context =>
        {
            var venue = new Venue($"Saha {Guid.NewGuid():N}", "Cd. 1", 40.98, 29.03, districtId);
            context.Venues.Add(venue);
            await context.SaveChangesAsync();
            return venue.Id;
        });
        var response = await _scene.SendAsync("POST", "/api/matches", organizerToken, new
        {
            venueId, type = "Mixed", startsAt = _scene.Clock.GetUtcNow().AddHours(hoursFromNow), teamSize, externalPlayerCount = external,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
