using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Gelen davetler uçtan uca (Dilim 10): Mert davetlerini görür, kabul edince kutudan düşer, maç iptal edilirse
/// "Cancelled" görünür, maç başlayınca düşer; başkası Mert'in davetini görmez.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MyInvitationsEndpointTests(ApiFixture fixture) : IAsyncLifetime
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
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", "/api/me/invitations", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task MertSeesHisInvitations_AcceptingRemovesOne_ACancelledMatchShowsCancelled_AStartedOneDisappears()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var code = await CodeOfAsync(mert.Token);

        var first = await _scene.CreateMatchAsync(ahmet.Token); // saate göre 1 saat sonra
        _scene.Clock.Advance(TimeSpan.FromMinutes(30));
        var second = await _scene.CreateMatchAsync(ahmet.Token); // ilkinden 30 dk sonra başlar
        var toFirst = await InviteAsync(first, ahmet.Token, code);
        var toSecond = await InviteAsync(second, ahmet.Token, code);

        using (var inbox = await ReadOk(await _scene.SendAsync("GET", "/api/me/invitations", mert.Token)))
        {
            var items = inbox.RootElement.EnumerateArray().ToList();
            Assert.Equal([toFirst, toSecond], items.Select(i => i.GetProperty("invitationId").GetGuid())); // en erken maç üstte
            Assert.Equal(["invitationId", "invitedAt", "isWeekly", "match"], items[0].EnumerateObject().Select(p => p.Name).Order());
            var match = items[0].GetProperty("match");
            Assert.Equal(["districtName", "id", "missingPlayers", "organizer", "startsAt", "state", "venueName"], match.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal((first, "Ahmet Y.", "Open", 13), (match.GetProperty("id").GetGuid(), match.GetProperty("organizer").GetString(), match.GetProperty("state").GetString(), match.GetProperty("missingPlayers").GetInt32()));
        }

        using (var emreInbox = await ReadOk(await _scene.SendAsync("GET", "/api/me/invitations", emre.Token)))
        {
            Assert.Empty(emreInbox.RootElement.EnumerateArray());
        }

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{first}/requests/{toFirst}/accept", mert.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{second}/cancel", ahmet.Token)).StatusCode);

        using (var afterward = await ReadOk(await _scene.SendAsync("GET", "/api/me/invitations", mert.Token)))
        {
            var only = Assert.Single(afterward.RootElement.EnumerateArray());
            Assert.Equal((toSecond, "Cancelled"), (only.GetProperty("invitationId").GetGuid(), only.GetProperty("match").GetProperty("state").GetString()));
        }

        _scene.Clock.Advance(TimeSpan.FromHours(2)); // ikinci maçın başlangıcı geçti
        using var later = await ReadOk(await _scene.SendAsync("GET", "/api/me/invitations", mert.Token));
        Assert.Empty(later.RootElement.EnumerateArray());
    }

    private async Task<Guid> InviteAsync(Guid matchId, string organizerToken, string code)
    {
        var response = await _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", organizerToken, new { playerCode = code });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<string> CodeOfAsync(string token)
    {
        using var me = await ReadOk(await _scene.SendAsync("GET", "/api/me", token));
        return me.RootElement.GetProperty("profile").GetProperty("playerCode").GetString()!;
    }

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
