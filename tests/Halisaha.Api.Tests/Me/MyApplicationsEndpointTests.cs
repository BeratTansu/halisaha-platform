using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Başvurularım uçtan uca (Dilim 10): Mert cevap bekleyen başvurularını görür; geri çekince ve kabul edilince listeden
/// düşer, kabul edilen maç "Maçlarım > yaklaşan"a geçer; başkası Mert'in başvurularını görmez.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MyApplicationsEndpointTests(ApiFixture fixture) : IAsyncLifetime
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
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", "/api/me/applications", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task MertSeesHisApplications_WithdrawingOrBeingAcceptedRemovesThem()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Koç");

        var sooner = await _scene.CreateMatchAsync(ahmet.Token); // saate göre 1 saat sonra
        _scene.Clock.Advance(TimeSpan.FromMinutes(1));
        var later = await _scene.CreateMatchAsync(ahmet.Token); // ilkinden 1 dk sonra başlar
        var toLater = await ApplyAsync(later, mert.Token);
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        var toSooner = await ApplyAsync(sooner, mert.Token); // başvuru sırası maç sırasının tersi

        using (var list = await ReadOk("/api/me/applications", mert.Token))
        {
            var items = list.RootElement.EnumerateArray().ToList();
            Assert.Equal([toSooner, toLater], items.Select(i => i.GetProperty("applicationId").GetGuid())); // en erken maç üstte
            Assert.Equal(["applicationId", "appliedAt", "match"], items[0].EnumerateObject().Select(p => p.Name).Order());
            var match = items[0].GetProperty("match");
            Assert.Equal(["districtName", "id", "missingPlayers", "organizer", "startsAt", "state", "venueName"], match.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal((sooner, "Ahmet Y.", "Open", 13), (match.GetProperty("id").GetGuid(), match.GetProperty("organizer").GetString(), match.GetProperty("state").GetString(), match.GetProperty("missingPlayers").GetInt32()));
        }

        using (var emreList = await ReadOk("/api/me/applications", emre.Token))
        {
            Assert.Empty(emreList.RootElement.EnumerateArray());
        }

        using (var invitations = await ReadOk("/api/me/invitations", mert.Token))
        {
            Assert.Empty(invitations.RootElement.EnumerateArray()); // başvuru gelen kutusuna girmez
        }

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{sooner}/requests/{toSooner}/withdraw", mert.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{later}/requests/{toLater}/accept", ahmet.Token)).StatusCode);

        using (var afterward = await ReadOk("/api/me/applications", mert.Token))
        {
            Assert.Empty(afterward.RootElement.EnumerateArray());
        }

        using var upcoming = await ReadOk("/api/me/matches", mert.Token);
        var only = Assert.Single(upcoming.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(later, only.GetProperty("match").GetProperty("id").GetGuid());
    }

    private async Task<Guid> ApplyAsync(Guid matchId, string token)
    {
        var response = await _scene.SendAsync("POST", $"/api/matches/{matchId}/applications", token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<JsonDocument> ReadOk(string url, string token)
    {
        var response = await _scene.SendAsync("GET", url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
