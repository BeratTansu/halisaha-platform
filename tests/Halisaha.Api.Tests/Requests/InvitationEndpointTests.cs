using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Requests;

/// <summary>
/// Davet uçtan uca (Dilim 10): kodla ya da birlikte oynadığın kişiye; organizatör listesinde "Invitation" olarak görünür;
/// davetli mevcut kabul endpoint'iyle kadroya girer; bekleyen davet boş yeri aşamaz (kilit altında sayılır).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class InvitationEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task ByCode_Is201_TheOrganizerSeesItAsInvitation_MertAccepts_AndIsInTheRoster()
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet.Token);

        var created = await Invite(matchId, _ahmet.Token, new { playerCode = await CodeOfAsync(_mert.Token) });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(created);
        var invitationId = json.RootElement.GetProperty("id").GetGuid();
        using (var list = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{matchId}/requests", _ahmet.Token)))
        {
            var item = Assert.Single(list.RootElement.EnumerateArray());
            Assert.Equal((invitationId, "Invitation", "Mert K."), (item.GetProperty("id").GetGuid(), item.GetProperty("type").GetString(), item.GetProperty("player").GetProperty("displayName").GetString()));
        }

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{matchId}/requests/{invitationId}/accept", _ahmet.Token), HttpStatusCode.Forbidden, "request.not_responder");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/requests/{invitationId}/accept", _mert.Token)).StatusCode);
        using var roster = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", _ahmet.Token));
        Assert.Equal(["Ahmet Y.", "Mert K."], roster.RootElement.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("displayName").GetString()));
    }

    [Fact]
    public async Task ById_OnlyAfterPlayingTogether_BeforeIsThe403()
    {
        var first = await _scene.CreateMatchAsync(_ahmet.Token);
        await MatchScenario.AssertProblemAsync(await Invite(first, _ahmet.Token, new { playerId = _mert.Id }), HttpStatusCode.Forbidden, "invitation.not_teammate");

        await _scene.JoinAsync(first, _ahmet.Token, _mert.Token);
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{first}/complete", _ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", $"/api/matches/{first}/attendance", _ahmet.Token,
            new { entries = new[] { new { playerId = _mert.Id, attendance = "Present" } } })).StatusCode);
        var next = await _scene.CreateMatchAsync(_ahmet.Token);

        Assert.Equal(HttpStatusCode.Created, (await Invite(next, _ahmet.Token, new { playerId = _mert.Id })).StatusCode);
    }

    [Fact]
    public async Task PendingInvitationsCannotOutnumberFreeSpots_WithdrawingOneFreesTheSlot()
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet.Token, capacity: 4, external: 1); // 2 boş yer
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var can = await _scene.RegisterAsync("Can", "Demir");

        var toMert = await Invite(matchId, _ahmet.Token, new { playerCode = await CodeOfAsync(_mert.Token) });
        Assert.Equal(HttpStatusCode.Created, (await Invite(matchId, _ahmet.Token, new { playerCode = await CodeOfAsync(emre.Token) })).StatusCode);
        await MatchScenario.AssertProblemAsync(
            await Invite(matchId, _ahmet.Token, new { playerCode = await CodeOfAsync(can.Token) }), HttpStatusCode.Conflict, "invitation.limit_reached");

        using var json = await MatchScenario.ReadJsonAsync(toMert);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/requests/{json.RootElement.GetProperty("id").GetGuid()}/withdraw", _ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Invite(matchId, _ahmet.Token, new { playerCode = await CodeOfAsync(can.Token) })).StatusCode);
    }

    [Fact]
    public async Task TwoInvitationsForTheLastFreeSpotSentTogether_OneIs201_TheOtherIs409()
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet.Token, capacity: 4, external: 2); // 1 boş yer
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var (mertCode, emreCode) = (await CodeOfAsync(_mert.Token), await CodeOfAsync(emre.Token));

        var responses = await Task.WhenAll(
            Invite(matchId, _ahmet.Token, new { playerCode = mertCode }),
            Invite(matchId, _ahmet.Token, new { playerCode = emreCode }));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        await MatchScenario.AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "invitation.limit_reached");
    }

    [Fact]
    public async Task AccessAndShape_Anonymous401_Player403_Both400_UnknownCode404_UnknownMatch404()
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet.Token);
        var emre = await _scene.RegisterAsync("Emre", "Koç");

        await MatchScenario.AssertProblemAsync(await Invite(matchId, token: null, new { playerCode = "HS-2222-2222" }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(
            await Invite(matchId, _mert.Token, new { playerCode = await CodeOfAsync(emre.Token) }), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(
            await Invite(matchId, _ahmet.Token, new { playerId = _mert.Id, playerCode = "HS-2222-2222" }), HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(await Invite(matchId, _ahmet.Token, new { playerCode = "HS-2222-2222" }), HttpStatusCode.NotFound, "player.not_found");
        await MatchScenario.AssertProblemAsync(
            await Invite(Guid.NewGuid(), _ahmet.Token, new { playerCode = await CodeOfAsync(emre.Token) }), HttpStatusCode.NotFound, "match.not_found");
    }

    private Task<HttpResponseMessage> Invite(Guid matchId, string? token, object body) =>
        _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", token, body);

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
