using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary>Birlikte oynadıklarım uçtan uca (Dilim 10, karar 1A): oynanan maçtan sonra, yalnızca gelenler, "Ad S.".</summary>
[Collection(ApiCollection.Name)]
public sealed class TeammatesEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Anonymous_Is401()
    {
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", "/api/me/teammates", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task AfterAPlayedMatch_AhmetSeesMertButNotCan_AndMertSeesAhmet_BeforeItNobody()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var can = await _scene.RegisterAsync("Can", "Demir");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, can.Token);

        using (var before = await ReadOk(await _scene.SendAsync("GET", "/api/me/teammates", ahmet.Token)))
        {
            Assert.Empty(before.RootElement.EnumerateArray()); // aynı kadroda olmak yetmez: maç oynanmadı
        }

        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/complete", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", $"/api/matches/{matchId}/attendance", ahmet.Token, new
        {
            entries = new object[] { new { playerId = mert.UserId, attendance = "Present" }, new { playerId = can.UserId, attendance = "Absent" } },
        })).StatusCode);

        using var ahmetList = await ReadOk(await _scene.SendAsync("GET", "/api/me/teammates", ahmet.Token));
        using var mertList = await ReadOk(await _scene.SendAsync("GET", "/api/me/teammates", mert.Token));

        var only = Assert.Single(ahmetList.RootElement.EnumerateArray());
        Assert.Equal((mert.UserId, "Mert K.", 1), (only.GetProperty("playerId").GetGuid(), only.GetProperty("displayName").GetString(), only.GetProperty("matchesTogether").GetInt32()));
        Assert.Equal(["displayName", "lastPlayedAt", "matchesTogether", "playerId", "position"], only.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(ahmet.UserId, Assert.Single(mertList.RootElement.EnumerateArray()).GetProperty("playerId").GetGuid());
    }

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
