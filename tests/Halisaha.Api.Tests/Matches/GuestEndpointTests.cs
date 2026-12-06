using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Dilim 17: +1'e ad ve pozisyon. Ahmet maçı açarken kuzeni Eren'i (kaleci) ve adını bilmediği bir arkadaşını getiriyor.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class GuestEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private Guid _ahmetId;
    private string _ahmet = null!;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_ahmetId, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private async Task<Guid> OpenWithErenAsync(string type = "WithOpponent")
    {
        var response = await _scene.PostMatchWithGuestsAsync(_ahmet,
            new object[] { new { name = "Eren Erkul", position = "Goalkeeper" }, new { name = (string?)null, position = (string?)null } }, type: type);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<JsonDocument> RosterAsync(Guid matchId, string? token = null) =>
        await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", token ?? _ahmet));

    [Fact]
    public async Task Create_TheRosterShowsTheShortName_AndThePosition_TheSurnameIsNeverStored()
    {
        var matchId = await OpenWithErenAsync();

        using var roster = await RosterAsync(matchId);
        var guests = roster.RootElement.GetProperty("guests").EnumerateArray().ToList();
        Assert.Equal(("Eren E.", "Goalkeeper"), (guests[0].GetProperty("displayName").GetString(), guests[0].GetProperty("position").GetString()));
        Assert.Equal(JsonValueKind.Null, guests[1].GetProperty("displayName").ValueKind);
        Assert.Equal(2, roster.RootElement.GetProperty("externalPlayerCount").GetInt32());
        Assert.DoesNotContain("Erkul", roster.RootElement.GetRawText());
        var stored = await fixture.QueryAsync(context => context.MatchGuests.Where(g => g.MatchId == matchId).Select(g => g.DisplayName).ToListAsync());
        Assert.DoesNotContain(stored, name => name != null && name.Contains("Erkul"));
    }

    [Fact]
    public async Task Create_ErenTakesTheGoal_OnTheLineup()
    {
        var matchId = await OpenWithErenAsync();

        using var roster = await RosterAsync(matchId);
        var goal = roster.RootElement.GetProperty("lineup").GetProperty("teams")[0].GetProperty("slots").EnumerateArray()
            .Single(s => s.GetProperty("line").GetString() == "Goalkeeper");
        Assert.Equal((true, 0), (goal.GetProperty("external").GetBoolean(), goal.GetProperty("guest").GetInt32()));
    }

    [Fact]
    public async Task Create_AnyoneWhoSeesTheRoster_SeesTheGuestName()
    {
        var matchId = await OpenWithErenAsync();
        var (_, stranger) = await _scene.RegisterAsync("Selin", "Aydın");

        using var roster = await RosterAsync(matchId, stranger);
        Assert.Equal("Eren E.", roster.RootElement.GetProperty("guests")[0].GetProperty("displayName").GetString());
    }

    [Theory]
    [InlineData("Eren 2")]
    [InlineData("E")]
    public async Task Create_ABadName_Is400(string name) =>
        await MatchScenario.AssertProblemAsync(
            await _scene.PostMatchWithGuestsAsync(_ahmet, new object[] { new { name } }), HttpStatusCode.BadRequest, "guest.invalid_name");

    [Fact]
    public async Task Update_TheOrganizerChoosesWhoIsOut_AndCanNameTheOther()
    {
        var matchId = await OpenWithErenAsync();
        string erenId;
        using (var before = await RosterAsync(matchId))
        {
            erenId = before.RootElement.GetProperty("guests")[0].GetProperty("id").GetString()!;
        }

        // Adsız arkadaş gelmiyor; Eren artık defans; yeni biri: Kaan.
        var response = await _scene.SendAsync("PUT", $"/api/matches/{matchId}/capacity", _ahmet, new
        {
            teamSize = 7,
            guests = new object[] { new { id = erenId, name = "Eren E.", position = "Defender" }, new { name = "Kaan Tok" } },
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var roster = await RosterAsync(matchId);
        var guests = roster.RootElement.GetProperty("guests").EnumerateArray().ToList();
        Assert.Equal([(erenId, "Eren E.", "Defender"), (guests[1].GetProperty("id").GetString()!, "Kaan T.", null)],
            guests.Select(g => (g.GetProperty("id").GetString()!, g.GetProperty("displayName").GetString(), g.GetProperty("position").GetString())));
    }

    [Fact]
    public async Task Update_AGuestIdThatIsGone_Is409()
    {
        var matchId = await OpenWithErenAsync();

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{matchId}/capacity", _ahmet,
                new { teamSize = 7, guests = new object[] { new { id = Guid.NewGuid() } } }),
            HttpStatusCode.Conflict, "match.guest_not_found");
    }

    [Fact]
    public async Task Update_CountAndListThatDisagree_Are400()
    {
        var matchId = await OpenWithErenAsync();

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{matchId}/capacity", _ahmet,
                new { teamSize = 7, externalPlayerCount = 3, guests = new object[] { new { name = "Kaan" } } }),
            HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public async Task Lineup_TheOrganizerMovesEren_AndTheSpotIsKept()
    {
        var matchId = await OpenWithErenAsync("Mixed");
        string erenId;
        using (var before = await RosterAsync(matchId))
        {
            erenId = before.RootElement.GetProperty("guests")[0].GetProperty("id").GetString()!;
        }

        var response = await _scene.SendAsync("PUT", $"/api/matches/{matchId}/lineup", _ahmet, new
        {
            formationA = "3-2-1",
            formationB = "3-2-1",
            placements = Array.Empty<object>(),
            guestPlacements = new object[] { new { guestId = erenId, team = "B", line = "Forward", order = 0 } },
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var roster = await RosterAsync(matchId);
        var teamB = roster.RootElement.GetProperty("lineup").GetProperty("teams").EnumerateArray().Single(t => t.GetProperty("team").GetString() == "B");
        var forward = teamB.GetProperty("slots").EnumerateArray().Single(s => s.GetProperty("line").GetString() == "Forward");
        Assert.Equal(0, forward.GetProperty("guest").GetInt32());
        Assert.True(roster.RootElement.GetProperty("lineup").GetProperty("isManual").GetBoolean());
    }

    [Fact]
    public async Task Lineup_AGuestThatIsGone_Is409()
    {
        var matchId = await OpenWithErenAsync("Mixed");

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{matchId}/lineup", _ahmet, new
            {
                formationA = "3-2-1",
                formationB = "3-2-1",
                placements = Array.Empty<object>(),
                guestPlacements = new object[] { new { guestId = Guid.NewGuid(), team = "A", line = "Forward", order = 0 } },
            }),
            HttpStatusCode.Conflict, "lineup.roster_changed");
    }

    [Fact]
    public async Task OrganizerDeletesTheAccount_TheGuestNamesHeWroteAreGone() // G5
    {
        var matchId = await OpenWithErenAsync();
        _scene.Clock.Advance(TimeSpan.FromHours(2)); // maç başladı: geçmiş olarak kalır, ama ad yine gider

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/deletion", _ahmet, new { password = "halisaha1" })).StatusCode);

        var names = await fixture.QueryAsync(context => context.MatchGuests.Where(g => g.MatchId == matchId).Select(g => g.DisplayName).ToListAsync());
        Assert.Equal(2, names.Count);
        Assert.All(names, Assert.Null);
    }
}
