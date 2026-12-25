using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Squads;

/// <summary>Takım testlerinin ortak adımları (Karar 42), hepsi gerçek uçlardan. Maç dört gün sonra, kendi ilçesinde.</summary>
public sealed class SquadScene(ApiFixture fixture) : IAsyncDisposable
{
    private int _venueId;

    public int VenueId => _venueId;

    public MatchScenario Scene { get; } = new(fixture);

    /// <summary>Kendi ilçesi: aramada yalnızca bu testin maçları görünür.</summary>
    public int DistrictId { get; private set; }

    public async Task StartAsync() => (_venueId, DistrictId) = await Scene.QueryAsync(async context =>
    {
        var used = context.Venues.Select(v => v.DistrictId);
        var districtId = await context.Districts.Where(d => !used.Contains(d.Id)).OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
        var venue = new Venue($"Saha {Guid.NewGuid():N}", "Moda Cd. 1", 40.98, 29.03, districtId);
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return (venue.Id, districtId);
    });

    public Task<(Guid UserId, string Token)> PlayerAsync(string firstName, string lastName = "Kaya") => Scene.RegisterAsync(firstName, lastName);

    public Task<HttpResponseMessage> SendAsync(string method, string url, string? token, object? body = null) => Scene.SendAsync(method, url, token, body);

    public async Task OkAsync(string method, string url, string token, object? body = null)
    {
        var response = await SendAsync(method, url, token, body);
        Assert.True(response.IsSuccessStatusCode, $"{method} {url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    public async Task FailsAsync(HttpStatusCode status, string code, string method, string url, string token, object? body = null) =>
        (await MatchScenario.AssertProblemAsync(await SendAsync(method, url, token, body), status, code)).Dispose();

    public async Task<JsonElement> GetAsync(string url, string token)
    {
        var response = await SendAsync("GET", url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.Clone();
    }

    public async Task<Guid> CreateSquadAsync(string captain, string name = "Kartallar")
    {
        var response = await SendAsync("POST", "/api/squads", captain, new { name, districtId = DistrictId, color = "Blue", tempo = "Balanced" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public async Task<string> LinkAsync(Guid squadId, string manager)
    {
        var response = await SendAsync("POST", $"/api/squads/{squadId}/link", manager);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("token").GetString()!;
    }

    /// <summary>Hepsi bağlantıyla katılır, sırayla (aynı an rastgele sıra vermesin).</summary>
    public async Task JoinAsync(Guid squadId, string manager, params string[] players)
    {
        var link = await LinkAsync(squadId, manager);
        foreach (var player in players)
        {
            await OkAsync("POST", $"/api/squad-links/{link}/accept", player);
            Scene.Clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    public Task<HttpResponseMessage> PostMatchAsync(string organizer, Guid? squadId, int teamSize = 2, string? tempo = null, double inHours = 96, bool weekly = false, string type = "Mixed") =>
        SendAsync("POST", "/api/matches", organizer, new
        {
            venueId = _venueId, type, startsAt = Scene.Clock.GetUtcNow().AddHours(inHours), teamSize, squadId, tempo, repeatsWeekly = weekly,
        });

    public async Task<Guid> CreateMatchAsync(
        string organizer, Guid? squadId, int teamSize = 2, string? tempo = null, double inHours = 96, bool weekly = false, string type = "Mixed")
    {
        var response = await PostMatchAsync(organizer, squadId, teamSize, tempo, inHours, weekly, type);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    public Task AnswerAsync(Guid matchId, string player, bool coming) => OkAsync("PUT", $"/api/matches/{matchId}/answer", player, new { coming });

    public Task AnnounceAsync(Guid matchId, string manager, bool listOpenSpots, params Guid[] players) =>
        OkAsync("PUT", $"/api/matches/{matchId}/squad-roster", manager, new { playerIds = players, listOpenSpots });

    public async Task<List<string?>> RosterAsync(Guid matchId, string viewer) =>
        [.. (await GetAsync($"/api/matches/{matchId}/roster", viewer)).GetProperty("players").EnumerateArray()
            .Select(p => p.GetProperty("displayName").GetString()).Order(StringComparer.Ordinal)];

    public async Task<List<(Guid Id, string? Tempo)>> SearchAsync(string viewer, string? tempo = null)
    {
        var response = await SendAsync("POST", "/api/matches/search", viewer, new { districtId = DistrictId, tempo });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return [.. json.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("id").GetGuid(), i.GetProperty("tempo").GetString()))];
    }

    public async Task<int> RunAsync<THandler>(Func<THandler, Task<int>> run)
        where THandler : notnull
    {
        using var scope = Scene.Services.CreateScope();
        return await run(scope.ServiceProvider.GetRequiredService<THandler>());
    }

    public ValueTask DisposeAsync() => Scene.DisposeAsync();
}
