using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Oynanan kadro uçtan uca (Dilim 22, N22-1): tamamlanınca ekrandaki saha kaydedilir (A), organizatör
/// <c>PUT …/played-lineup</c> ile onaylar ya da düzeltir (C). Ahmet organizatör, Mert kadroda; 7'ye 7 karma.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlayedLineupEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private string _mert = null!;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
        _matchId = await _scene.CreateMatchAsync(_ahmet);
        await _scene.JoinAsync(_matchId, _ahmet, _mert);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Complete_KeepsThePitchThatWasOnScreen_AsThePlayedLineup()
    {
        using var before = await RosterAsync(_ahmet);
        Assert.Equal(JsonValueKind.Null, before.RootElement.GetProperty("playedLineup").ValueKind);

        await CompleteAsync();

        using var after = await RosterAsync(_mert);
        Assert.Equal("Plan", after.RootElement.GetProperty("playedLineup").GetString());
        Assert.Equal(Teams(before), Teams(after));
    }

    [Fact]
    public async Task Confirm_WithoutABody_Is204_AndTheSourceBecomesOrganizerConfirmed()
    {
        await CompleteAsync();
        using var before = await RosterAsync(_ahmet);

        var response = await _scene.SendAsync("PUT", Url, _ahmet);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var after = await RosterAsync(_ahmet);
        Assert.Equal("OrganizerConfirmed", after.RootElement.GetProperty("playedLineup").GetString());
        Assert.Equal(Teams(before), Teams(after));
    }

    // Gövde var ama placements yok: yine "böyle oynadık" (istemci boş nesne gönderebilir).
    [Fact]
    public async Task Confirm_WithAnEmptyObject_IsAlsoAConfirmation()
    {
        await CompleteAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", Url, _ahmet, new { })).StatusCode);

        using var roster = await RosterAsync(_ahmet);
        Assert.Equal("OrganizerConfirmed", roster.RootElement.GetProperty("playedLineup").GetString());
    }

    [Fact]
    public async Task Correct_MovesAPlayer_AndTheRosterShowsTheCorrection()
    {
        await CompleteAsync();
        var (ahmetId, mertId) = await IdsAsync();

        var response = await _scene.SendAsync("PUT", Url, _ahmet, new
        {
            formationA = "3-2-1",
            formationB = "3-2-1",
            placements = new object[]
            {
                new { playerId = ahmetId, team = "A", line = "Goalkeeper", order = 0 },
                new { playerId = mertId, team = "B", line = "Defender", order = 2 },
            },
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var roster = await RosterAsync(_mert);
        var teamB = roster.RootElement.GetProperty("lineup").GetProperty("teams").EnumerateArray().Single(t => t.GetProperty("team").GetString() == "B");
        Assert.Equal("3-2-1", teamB.GetProperty("formation").GetString());
        var mertIndex = roster.RootElement.GetProperty("players").EnumerateArray().Select((p, i) => (p, i)).Single(x => x.p.GetProperty("isMe").GetBoolean()).i;
        var defenders = teamB.GetProperty("slots").EnumerateArray().Where(s => s.GetProperty("line").GetString() == "Defender").ToList();
        Assert.Equal(mertIndex, defenders[2].GetProperty("player").GetInt32());
    }

    [Fact]
    public async Task Correct_LeavingSomeoneOut_Is400_AndABrokenBodyIsAValidationError()
    {
        await CompleteAsync();
        var (ahmetId, _) = await IdsAsync();

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _ahmet, new
        {
            formationA = "3-2-1",
            formationB = "3-2-1",
            placements = new[] { new { playerId = ahmetId, team = "A", line = "Goalkeeper", order = 0 } },
        }), HttpStatusCode.BadRequest, "lineup.played_incomplete");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _ahmet, new
        {
            formationA = "3-2-1",
            placements = new[] { new { playerId = ahmetId, line = "Goalkeeper", order = 0 } },
        }), HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public async Task Confirm_ByAPlayer_Is403_BeforeCompletion409_After48Hours409_Anonymous401()
    {
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _ahmet), HttpStatusCode.Conflict, "lineup.played_match_not_completed");

        await CompleteAsync();
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _mert), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{Guid.NewGuid()}/played-lineup", _ahmet), HttpStatusCode.NotFound, "match.not_found");

        _scene.Clock.Advance(TimeSpan.FromHours(48) + TimeSpan.FromMinutes(1));
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", Url, _ahmet), HttpStatusCode.Conflict, "lineup.played_window_closed");
    }

    private string Url => $"/api/matches/{_matchId}/played-lineup";

    private async Task CompleteAsync()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", _ahmet)).StatusCode);
    }

    private async Task<JsonDocument> RosterAsync(string token)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{_matchId}/roster", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    /// <summary>Organizatörün gördüğü kadrodan Id'ler (yalnızca ona dolu): Ahmet başta, Mert ikinci.</summary>
    private async Task<(Guid Ahmet, Guid Mert)> IdsAsync()
    {
        using var roster = await RosterAsync(_ahmet);
        var players = roster.RootElement.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("playerId").GetGuid()).ToList();
        return (players[0], players[1]);
    }

    private static string Teams(JsonDocument roster) => roster.RootElement.GetProperty("lineup").GetProperty("teams").GetRawText();
}
