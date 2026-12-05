using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Dilim 15 uçtan uca: kadro cevabındaki <c>lineup</c>. Kuralın ayrıntısı domain testlerinde (LineupsTests); burada sözleşme:
/// alan adları, enum'ların metin olması, yerin <c>players</c> listesindeki sırayı göstermesi, kadrodan olmayanın da görmesi.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RosterLineupEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private string _deniz = null!;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var (_, mert) = await _scene.RegisterAsync("Mert", "Kaya");
        (_, _deniz) = await _scene.RegisterAsync("Deniz", "Ak");

        // 6 kişilik karma (3'e 3), Ahmet'in getirdiği bir kişi; senaryodaki herkes forvet.
        _matchId = await _scene.CreateMatchAsync(_ahmet, teamSize: 3, external: 1);
        await _scene.JoinAsync(_matchId, _ahmet, mert);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task TheRoster_ComesWithItsLineup_TwoTeams_SlotsPointIntoThePlayersList()
    {
        using var json = await RosterAsync(_ahmet);
        var root = json.RootElement;
        var lineup = root.GetProperty("lineup");

        Assert.False(lineup.GetProperty("hasOpponent").GetBoolean());
        var teams = lineup.GetProperty("teams").EnumerateArray().ToList();
        Assert.Equal(["A", "B"], teams.Select(t => t.GetProperty("team").GetString()));
        Assert.All(teams, t => Assert.Equal("1-1-0", t.GetProperty("formation").GetString()));
        Assert.All(teams, t => Assert.Equal(3, t.GetProperty("slots").GetArrayLength()));

        // İki forvet ayrı takımlara; listede Ahmet (organizatör) önce: A'daki oyuncu 0, B'deki 1.
        Assert.Equal([0], PlayersOf(teams[0]));
        Assert.Equal([1], PlayersOf(teams[1]));
        Assert.Equal("Ahmet Y.", root.GetProperty("players")[0].GetProperty("displayName").GetString());

        // Dışarıdan gelen, boş yeri çok olan takıma (eşitse A); 1-1-0'da forvet hattı yok, forvet orta sahaya iner.
        var aSlots = teams[0].GetProperty("slots").EnumerateArray().ToList();
        Assert.Equal(["Goalkeeper", "Defender", "Midfielder"], aSlots.Select(s => s.GetProperty("line").GetString()));
        Assert.Single(aSlots, s => s.GetProperty("external").GetBoolean());
        Assert.Equal(JsonValueKind.Null, teams[1].GetProperty("slots")[0].GetProperty("player").ValueKind);
    }

    [Fact]
    public async Task AStranger_SeesTheSamePitch()
    {
        using var mine = await RosterAsync(_ahmet);
        using var theirs = await RosterAsync(_deniz);

        Assert.Equal(mine.RootElement.GetProperty("lineup").GetRawText(), theirs.RootElement.GetProperty("lineup").GetRawText());
    }

    private async Task<JsonDocument> RosterAsync(string token)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{_matchId}/roster", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    private static int[] PlayersOf(JsonElement team) =>
        [.. team.GetProperty("slots").EnumerateArray()
            .Where(s => s.GetProperty("player").ValueKind == JsonValueKind.Number)
            .Select(s => s.GetProperty("player").GetInt32())];
}
