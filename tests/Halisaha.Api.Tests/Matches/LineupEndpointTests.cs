using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Dilim 16 uçtan uca: <c>PUT</c> ve <c>DELETE /api/matches/{id}/lineup</c>, erişim politikası ve kadro cevabının yeni alanları
/// (<c>playerId</c> yalnızca organizatöre, <c>isManual</c>, <c>formations</c>). Kuralın ayrıntısı domain testlerinde.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LineupEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private string _mert = null!;
    private string _deniz = null!;
    private Guid _ahmetId;
    private Guid _mertId;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_ahmetId, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
        (_, _deniz) = await _scene.RegisterAsync("Deniz", "Ak");

        _matchId = await _scene.CreateMatchAsync(_ahmet, teamSize: 7); // 7'ye 7 karma
        await _scene.JoinAsync(_matchId, _ahmet, _mert);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task TheOrganizer_PlacesMert_AndEveryoneSeesIt_ResetBringsTheRuleBack()
    {
        var body = Plan("3-2-1", "2-3-1", (_mertId, "B", "Goalkeeper", 0), (_ahmetId, "A", "Forward", 0));

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", Url, _ahmet, body)).StatusCode);

        using var seen = await RosterAsync(_deniz);
        var lineup = seen.RootElement.GetProperty("lineup");
        Assert.True(lineup.GetProperty("isManual").GetBoolean());
        Assert.Equal(["3-2-1", "2-3-1", "2-2-2", "3-1-2"], lineup.GetProperty("formations").EnumerateArray().Select(f => f.GetString()));
        var teams = lineup.GetProperty("teams");
        Assert.Equal(("3-2-1", "2-3-1"), (teams[0].GetProperty("formation").GetString(), teams[1].GetProperty("formation").GetString()));
        Assert.Equal(1, teams[1].GetProperty("slots")[0].GetProperty("player").GetInt32());   // Mert (listede 1) B'nin kalesinde
        Assert.Equal(0, teams[0].GetProperty("slots")[6].GetProperty("player").GetInt32());   // Ahmet A'nın forvetinde

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", Url, _ahmet)).StatusCode);
        using var reset = await RosterAsync(_ahmet);
        Assert.False(reset.RootElement.GetProperty("lineup").GetProperty("isManual").GetBoolean());
    }

    [Fact]
    public async Task PlayerIds_GoOnlyToTheOrganizer()
    {
        using var organizer = await RosterAsync(_ahmet);
        using var player = await RosterAsync(_mert);
        using var stranger = await RosterAsync(_deniz);

        Assert.Equal([_ahmetId, _mertId], organizer.RootElement.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("playerId").GetGuid()));
        Assert.All(player.RootElement.GetProperty("players").EnumerateArray(), p => Assert.Equal(JsonValueKind.Null, p.GetProperty("playerId").ValueKind));
        Assert.All(stranger.RootElement.GetProperty("players").EnumerateArray(), p => Assert.Equal(JsonValueKind.Null, p.GetProperty("playerId").ValueKind));
    }

    [Fact]
    public async Task AccessPolicy_401_403_404()
    {
        var body = Plan("3-2-1", "3-2-1");

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, null, body), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _mert, body), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("DELETE", Url, _deniz), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{Guid.NewGuid()}/lineup", _ahmet, body), HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task BadBodies_Are400_AStrangerInThePlan_Is409()
    {
        using var missing = await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", Url, _ahmet, new { formationA = "3-2-1", formationB = "3-2-1" }), HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", Url, _ahmet, Plan("üç-iki-bir", "3-2-1")), HttpStatusCode.BadRequest, "lineup.invalid_formation");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", Url, _ahmet, Plan("4-4-2", "3-2-1")), HttpStatusCode.BadRequest, "lineup.invalid_formation");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", Url, _ahmet, Plan("3-2-1", "3-2-1", (_mertId, "A", "Forward", 1))), HttpStatusCode.BadRequest, "lineup.invalid_slot");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", Url, _ahmet, Plan("3-2-1", "3-2-1", (Guid.NewGuid(), "A", "Forward", 0))), HttpStatusCode.Conflict, "lineup.roster_changed");
    }

    [Fact]
    public async Task AfterTheStart_TheLineupIsLocked()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(2));

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _ahmet, Plan("3-2-1", "3-2-1")), HttpStatusCode.Conflict, "match.started");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("DELETE", Url, _ahmet), HttpStatusCode.Conflict, "match.started");
    }

    [Fact]
    public async Task WithAnOpponent_TheTopHalfIsTheirs()
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet, teamSize: 7, type: "WithOpponent");
        var url = $"/api/matches/{matchId}/lineup";

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", url, _ahmet, Plan("3-2-1", "3-2-1")), HttpStatusCode.BadRequest, "lineup.opponent_half");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", url, _ahmet, Plan("2-2-2", null, (_ahmetId, "A", "Goalkeeper", 0)))).StatusCode);

        var response = await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", _ahmet);
        using var json = await MatchScenario.ReadJsonAsync(response);
        var team = Assert.Single(json.RootElement.GetProperty("lineup").GetProperty("teams").EnumerateArray());
        Assert.Equal("2-2-2", team.GetProperty("formation").GetString());
    }

    private string Url => $"/api/matches/{_matchId}/lineup";

    private static object Plan(string? a, string? b, params (Guid Player, string Team, string Line, int Order)[] placements) => new
    {
        formationA = a,
        formationB = b,
        placements = placements.Select(p => new { playerId = p.Player, team = p.Team, line = p.Line, order = p.Order }).ToArray(),
    };

    private async Task<JsonDocument> RosterAsync(string token)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{_matchId}/roster", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
