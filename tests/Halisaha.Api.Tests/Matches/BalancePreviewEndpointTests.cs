using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Dilim 18 uçtan uca: <c>POST /api/matches/{id}/lineup/balance-preview</c>. Öneri hiçbir şey yazmaz; "Uygula" mevcut
/// <c>PUT …/lineup</c>. Erişim politikası ve 400/409'lar. Algoritmanın ayrıntısı domain testlerinde (TeamBalancerTests).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class BalancePreviewEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private string _mert = null!;
    private Guid _ahmetId;
    private Guid _mertId;
    private Guid _emreId;
    private Guid _denizId;
    private string _emre = null!;
    private string _deniz = null!;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_ahmetId, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
        (_emreId, _emre) = await _scene.RegisterAsync("Emre", "Demir");
        (_denizId, _deniz) = await _scene.RegisterAsync("Deniz", "Ak");

        // Ahmet ve Mert güçlü (5), Emre ve Deniz zayıf (1); hepsi forvet.
        await SetLevelAsync(_ahmetId, 5);
        await SetLevelAsync(_mertId, 5);
        await SetLevelAsync(_emreId, 1);
        await SetLevelAsync(_denizId, 1);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task ThePreview_SplitsTheStrongPlayers_WritesNothing_AndPutAppliesIt()
    {
        var matchId = await FourPlayerMatchAsync();

        var response = await _scene.SendAsync("POST", Url(matchId), _ahmet, new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        var root = json.RootElement;

        Assert.Equal(0, root.GetProperty("differencePercent").GetInt32());
        Assert.Equal((0, 0), (root.GetProperty("goalkeepersA").GetInt32(), root.GetProperty("goalkeepersB").GetInt32()));
        Assert.True(root.TryGetProperty("moved", out _));
        var roster = root.GetProperty("roster");
        Assert.DoesNotContain("strength", roster.ToString(), StringComparison.OrdinalIgnoreCase); // oyuncu başına güç yok (18-6)

        // Dilim 25: dengenin puanı ve beş ölçüt, önem sırasıyla.
        var balance = root.GetProperty("balance");
        Assert.InRange(balance.GetProperty("total").GetInt32(), 0, 100);
        Assert.Equal(
            ["Strength", "PositionFit", "LineMatchup", "AttributeBalance", "Variety"],
            balance.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("criterion").GetString()));
        Assert.Equal([5, 4, 3, 2, 1], balance.GetProperty("criteria").EnumerateArray().Select(c => c.GetProperty("weight").GetInt32()));
        Assert.Equal(100, balance.GetProperty("criteria")[0].GetProperty("score").GetInt32()); // güçler eşit

        // Taslağın puanı (elle değiştirmeden) önizlemenin puanı.
        var score = await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, PlanFrom(roster.GetProperty("lineup"), roster.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("playerId").GetGuid()).ToList()));
        Assert.Equal(HttpStatusCode.OK, score.StatusCode);
        using (var scored = await MatchScenario.ReadJsonAsync(score))
        {
            Assert.Equal(balance.GetProperty("total").GetInt32(), scored.RootElement.GetProperty("total").GetInt32());
        }

        var ids = roster.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("playerId").GetGuid()).ToList();
        var teamOf = TeamsOf(roster.GetProperty("lineup"), ids);
        Assert.NotEqual(teamOf[_ahmetId], teamOf[_mertId]);
        Assert.NotEqual(teamOf[_emreId], teamOf[_denizId]);
        Assert.True(roster.GetProperty("lineup").GetProperty("isManual").GetBoolean());

        // Hiçbir şey yazılmadı: kadro hâlâ otomatik.
        using (var before = await RosterAsync(matchId))
        {
            Assert.False(before.RootElement.GetProperty("lineup").GetProperty("isManual").GetBoolean());
        }

        // "Uygula" = önerinin yerleri mevcut PUT'la.
        var put = await _scene.SendAsync("PUT", $"/api/matches/{matchId}/lineup", _ahmet, PlanFrom(roster.GetProperty("lineup"), ids));
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        using var after = await RosterAsync(matchId);
        var saved = after.RootElement.GetProperty("lineup");
        Assert.True(saved.GetProperty("isManual").GetBoolean());
        Assert.Equal(teamOf, TeamsOf(saved, ids));
    }

    [Fact]
    public async Task GuestLevels_AreUsedButNotStored_AndAreChecked()
    {
        var created = await _scene.PostMatchWithGuestsAsync(_ahmet, new object[] { new { name = "Eren Erkul", position = "Goalkeeper" } }, teamSize: 2);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid matchId;
        using (var json = await MatchScenario.ReadJsonAsync(created))
        {
            matchId = json.RootElement.GetProperty("id").GetGuid();
        }

        await _scene.JoinAsync(matchId, _ahmet, _emre);
        Guid erenId;
        using (var roster = await RosterAsync(matchId))
        {
            erenId = roster.RootElement.GetProperty("guests")[0].GetProperty("id").GetGuid();
        }

        var ok = await _scene.SendAsync("POST", Url(matchId), _ahmet, new { guestLevels = new[] { new { guestId = erenId, level = 4 } } });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using (var preview = await MatchScenario.ReadJsonAsync(ok))
        {
            // Ahmet 5, Emre 1, Eren 4 (2'ye 2 değil: 3 kişi, 2–1): Eren ve Emre bir arada, Ahmet karşıda (5 – 5).
            Assert.Equal(0, preview.RootElement.GetProperty("differencePercent").GetInt32());
        }

        // Seviye hiçbir yere yazılmaz: maçın +1 satırında seviye kolonu yok, kaydedilen yalnızca ad ve pozisyon.
        var columns = await _scene.QueryAsync(context => Task.FromResult(
            context.Model.FindEntityType(typeof(Halisaha.Domain.Entities.MatchGuest))!.GetProperties().Select(p => p.Name).ToList()));
        Assert.DoesNotContain(columns, c => c.Contains("Level", StringComparison.OrdinalIgnoreCase) || c.Contains("Strength", StringComparison.OrdinalIgnoreCase));

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", Url(matchId), _ahmet, new { guestLevels = new[] { new { guestId = erenId, level = 6 } } }),
            HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", Url(matchId), _ahmet, new { guestLevels = new[] { new { guestId = erenId, level = 3 }, new { guestId = erenId, level = 4 } } }),
            HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", Url(matchId), _ahmet, new { guestLevels = new[] { new { guestId = Guid.NewGuid(), level = 3 } } }),
            HttpStatusCode.Conflict, "lineup.roster_changed");
    }

    [Fact]
    public async Task NoBody_IsFine()
    {
        var matchId = await FourPlayerMatchAsync();

        var response = await _scene.SendAsync("POST", Url(matchId), _ahmet);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AccessPolicy_401_403_404()
    {
        var matchId = await FourPlayerMatchAsync();

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url(matchId), null, new { }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url(matchId), _mert, new { }), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url(Guid.NewGuid()), _ahmet, new { }), HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task Conflicts_WithOpponent_TooFew_Started()
    {
        var opponent = await _scene.CreateMatchAsync(_ahmet, teamSize: 7, type: "WithOpponent");
        await _scene.JoinAsync(opponent, _ahmet, _mert);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url(opponent), _ahmet, new { }), HttpStatusCode.Conflict, "lineup.balance_mixed_only");

        var alone = await _scene.CreateMatchAsync(_ahmet, teamSize: 7);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url(alone), _ahmet, new { }), HttpStatusCode.Conflict, "lineup.balance_too_few");

        var matchId = await FourPlayerMatchAsync();
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url(matchId), _ahmet, new { }), HttpStatusCode.Conflict, "match.started");
    }

    [Fact]
    public async Task TheScore_FollowsAManualEdit_AndWritesNothing()
    {
        // Ahmet ve Mert güçlü (5), Emre ve Deniz zayıf (1): ikisi bir takımda olunca güç ölçütü sıfır.
        var matchId = await FourPlayerMatchAsync();
        await SetLevelAsync(_ahmetId, 5);
        await SetLevelAsync(_mertId, 5);
        await SetLevelAsync(_emreId, 1);
        await SetLevelAsync(_denizId, 1);

        var stacked = await ScoreAsync(matchId, (_ahmetId, "A", "Goalkeeper"), (_mertId, "A", "Defender"), (_emreId, "B", "Goalkeeper"), (_denizId, "B", "Defender"));
        var fair = await ScoreAsync(matchId, (_ahmetId, "A", "Goalkeeper"), (_emreId, "A", "Defender"), (_mertId, "B", "Goalkeeper"), (_denizId, "B", "Defender"));

        Assert.Equal(0, stacked.GetProperty("criteria")[0].GetProperty("score").GetInt32());
        Assert.Equal(100, fair.GetProperty("criteria")[0].GetProperty("score").GetInt32());
        Assert.True(fair.GetProperty("total").GetInt32() > stacked.GetProperty("total").GetInt32());
        using var roster = await RosterAsync(matchId);
        Assert.False(roster.RootElement.GetProperty("lineup").GetProperty("isManual").GetBoolean());
    }

    [Fact]
    public async Task TheScore_HasThePutRules_AndThePreviewChecks()
    {
        var matchId = await FourPlayerMatchAsync();
        object Body(string formation, params object[] placements) => new { formationA = formation, formationB = "1-0-0", placements };

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, new { formationA = "1-0-0", formationB = "1-0-0" }),
            HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, Body("2-2-1")), HttpStatusCode.BadRequest, "lineup.invalid_formation");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, Body("1-0-0",
                new { playerId = _ahmetId, team = "A", line = "Goalkeeper", order = 0 }, new { playerId = _mertId, team = "A", line = "Goalkeeper", order = 0 })),
            HttpStatusCode.BadRequest, "lineup.slot_taken");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, Body("1-0-0", new { playerId = Guid.NewGuid(), team = "A", line = "Goalkeeper", order = 0 })),
            HttpStatusCode.Conflict, "lineup.roster_changed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, new { formationA = "1-0-0", formationB = "1-0-0", placements = Array.Empty<object>(), guestLevels = new[] { new { guestId = Guid.NewGuid(), level = 9 } } }),
            HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", ScoreUrl(matchId), null, Body("1-0-0")), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", ScoreUrl(matchId), _mert, Body("1-0-0")), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", ScoreUrl(Guid.NewGuid()), _ahmet, Body("1-0-0")), HttpStatusCode.NotFound, "match.not_found");

        var empty = await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, Body("1-0-0")); // kimse yerleştirilmemiş: kural dizer
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
    }

    private async Task<JsonElement> ScoreAsync(Guid matchId, params (Guid Id, string Team, string Line)[] placements)
    {
        var response = await _scene.SendAsync("POST", ScoreUrl(matchId), _ahmet, new
        {
            formationA = "1-0-0",
            formationB = "1-0-0",
            placements = placements.Select(p => new { playerId = p.Id, team = p.Team, line = p.Line, order = 0 }).ToArray(),
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.Clone();
    }

    private static string ScoreUrl(Guid matchId) => $"/api/matches/{matchId}/lineup/balance-score";

    private async Task<Guid> FourPlayerMatchAsync()
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet, teamSize: 2); // 2'ye 2 karma
        await _scene.JoinAsync(matchId, _ahmet, _mert);
        await _scene.JoinAsync(matchId, _ahmet, _emre);
        await _scene.JoinAsync(matchId, _ahmet, _deniz);
        return matchId;
    }

    private static string Url(Guid matchId) => $"/api/matches/{matchId}/lineup/balance-preview";

    private async Task<JsonDocument> RosterAsync(Guid matchId)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", _ahmet);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    private Task SetLevelAsync(Guid userId, int level) => _scene.QueryAsync(async context =>
    {
        // Test verisi: seviye doğrudan kolona (üretimde yalnızca profil soruları yazar, Dilim 22).
        return await context.PlayerProfiles.Where(p => p.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SkillLevel, level));
    });

    private static Dictionary<Guid, string> TeamsOf(JsonElement lineup, IReadOnlyList<Guid> ids) =>
        lineup.GetProperty("teams").EnumerateArray()
            .SelectMany(team => team.GetProperty("slots").EnumerateArray()
                .Where(s => s.GetProperty("player").ValueKind == JsonValueKind.Number)
                .Select(s => (Id: ids[s.GetProperty("player").GetInt32()], Team: team.GetProperty("team").GetString()!)))
            .ToDictionary(x => x.Id, x => x.Team);

    private static object PlanFrom(JsonElement lineup, IReadOnlyList<Guid> ids)
    {
        var teams = lineup.GetProperty("teams").EnumerateArray().ToList();
        var placements = new List<object>();
        foreach (var team in teams)
        {
            var orders = new Dictionary<string, int>();
            foreach (var slot in team.GetProperty("slots").EnumerateArray())
            {
                var line = slot.GetProperty("line").GetString()!;
                var order = orders.GetValueOrDefault(line);
                orders[line] = order + 1;
                if (slot.GetProperty("player").ValueKind == JsonValueKind.Number)
                {
                    placements.Add(new { playerId = ids[slot.GetProperty("player").GetInt32()], team = team.GetProperty("team").GetString(), line, order });
                }
            }
        }

        return new
        {
            formationA = teams[0].GetProperty("formation").GetString(),
            formationB = teams[1].GetProperty("formation").GetString(),
            placements,
        };
    }
}
