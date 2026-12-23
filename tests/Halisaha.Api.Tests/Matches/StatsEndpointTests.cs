using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Skor, gol ve asist uçtan uca (Dilim 30). Ahmet 2'ye 2 karma maç açar; Mert, Emre ve Can katılır, herkes "geldi". Takımlar maç
/// tamamlanırken kurulur; test kimin hangi takımda olduğunu cevaptan okur.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class StatsEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private (Guid Id, string Token) _can;
    private Guid _match;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Demir");
        _can = await _scene.RegisterAsync("Can", "Şahin");
        _match = await _scene.CreateMatchAsync(_ahmet.Token, teamSize: 2);
        foreach (var player in new[] { _mert, _emre, _can })
        {
            await _scene.JoinAsync(_match, _ahmet.Token, player.Token);
        }

        _scene.Clock.Advance(TimeSpan.FromDays(3));
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task TheWholeStory_FromTheDeclarationToTheProfile()
    {
        await CompleteAsync(new { scoreA = 5, scoreB = 5 });
        await Ok("PUT", Url("stats/mine"), _mert.Token, new { goals = 3, assists = 1 });

        // Herkes görür, "onay bekliyor"; istatistikte henüz yok.
        using (var pending = await StatsAsync(_can.Token))
        {
            var scorer = Assert.Single(pending.RootElement.GetProperty("scorers").EnumerateArray());
            Assert.Equal(("Mert K.", 3, 1, true), Scorer(scorer));
            Assert.Equal(JsonValueKind.Null, pending.RootElement.GetProperty("approvals").ValueKind);
        }

        Assert.Equal((0, 0), await TotalsAsync(_mert.Token));

        await Ok("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_mert.Id, (3, 1), (2, 1)));

        using (var approved = await StatsAsync(_mert.Token))
        {
            Assert.Equal(("Mert K.", 2, 1, false), Scorer(Assert.Single(approved.RootElement.GetProperty("scorers").EnumerateArray())));
            var mine = approved.RootElement.GetProperty("mine");
            Assert.Equal((3, 2), (mine.GetProperty("declared").GetProperty("goals").GetInt32(), mine.GetProperty("approved").GetProperty("goals").GetInt32()));
            Assert.Equal(JsonValueKind.Null, approved.RootElement.GetProperty("declarableUntil").ValueKind);
        }

        Assert.Equal((2, 1), await TotalsAsync(_mert.Token));
        using var history = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/stats", _mert.Token));
        var played = Assert.Single(history.RootElement.GetProperty("matches").EnumerateArray());
        Assert.Equal((5, 5, "Drawn", false), (
            played.GetProperty("ourScore").GetInt32(), played.GetProperty("theirScore").GetInt32(),
            played.GetProperty("outcome").GetString(), played.GetProperty("pending").GetBoolean()));
    }

    [Fact]
    public async Task WinAndLoss_AreReadFromEachPlayersSide()
    {
        await CompleteAsync(new { scoreA = 4, scoreB = 1 });

        using var sheet = await StatsAsync(_ahmet.Token);
        foreach (var row in sheet.RootElement.GetProperty("approvals").GetProperty("players").EnumerateArray())
        {
            var token = new[] { _ahmet, _mert, _emre, _can }.Single(p => p.Id == row.GetProperty("playerId").GetGuid()).Token;
            using var stats = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/stats", token));
            var totals = stats.RootElement.GetProperty("totals");
            var inA = row.GetProperty("team").GetString() == "A";

            Assert.Equal((inA ? 1 : 0, 0, inA ? 0 : 1), (
                totals.GetProperty("won").GetInt32(), totals.GetProperty("drawn").GetInt32(), totals.GetProperty("lost").GetInt32()));
            var match = stats.RootElement.GetProperty("matches")[0];
            Assert.Equal(inA ? (4, 1, "Won") : (1, 4, "Lost"), (
                match.GetProperty("ourScore").GetInt32(), match.GetProperty("theirScore").GetInt32(), match.GetProperty("outcome").GetString()));
        }
    }

    [Fact]
    public async Task WithoutAScore_TheListWaits_AndTheScoreCanComeLater()
    {
        await CompleteAsync(null);
        await Ok("PUT", Url("stats/mine"), _mert.Token, new { goals = 1, assists = 0 });

        await Problem("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_mert.Id, (1, 0), (1, 0)), HttpStatusCode.Conflict, "stats.score_required");

        await Ok("PUT", Url("score"), _ahmet.Token, new { scoreA = 3, scoreB = 3 });
        await Ok("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_mert.Id, (1, 0), (1, 0)));
        Assert.Equal((1, 0), await TotalsAsync(_mert.Token));
    }

    [Fact]
    public async Task TooManyGoals_SaysWhichTeamAndHowMany()
    {
        await CompleteAsync(new { scoreA = 1, scoreB = 1 });
        await Ok("PUT", Url("stats/mine"), _mert.Token, new { goals = 4, assists = 3 });
        using var sheet = await StatsAsync(_ahmet.Token);
        var team = sheet.RootElement.GetProperty("approvals").GetProperty("players").EnumerateArray()
            .Single(p => p.GetProperty("playerId").GetGuid() == _mert.Id).GetProperty("team").GetString();

        using var problem = await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_mert.Id, (4, 3), (4, 3))), HttpStatusCode.Conflict, "stats.exceeds_score");

        Assert.Equal(
            [(team, "Goals", 3), (team, "Assists", 2)],
            problem.RootElement.GetProperty("overflows").EnumerateArray()
                .Select(o => (o.GetProperty("team").GetString(), o.GetProperty("kind").GetString()!, o.GetProperty("excess").GetInt32())));
        Assert.Equal((0, 0), await TotalsAsync(_mert.Token));
    }

    [Fact]
    public async Task WhoMayDoWhat()
    {
        await CompleteAsync(new { scoreA = 3, scoreB = 3 });
        var (_, stranger) = await _scene.RegisterAsync("Selin", "Ak");

        await Problem("PUT", Url("stats/mine"), stranger, new { goals = 1, assists = 0 }, HttpStatusCode.Forbidden, "stats.not_participant");
        await Problem("PUT", Url("score"), _mert.Token, new { scoreA = 9, scoreB = 0 }, HttpStatusCode.Forbidden, "match.not_organizer");
        await Problem("PUT", Url("stats/approvals"), _mert.Token, Approval(_mert.Id, (1, 0), (1, 0)), HttpStatusCode.Forbidden, "match.not_organizer");
        await Problem("PUT", Url("stats/mine"), null, new { goals = 1, assists = 0 }, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await Problem("GET", Url("stats"), null, null, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await Problem("GET", $"/api/matches/{Guid.NewGuid()}/stats", _mert.Token, null, HttpStatusCode.NotFound, "match.not_found");
    }

    [Theory]
    [InlineData("{\"goals\":1}", "stats.incomplete")]
    [InlineData("{\"goals\":-1,\"assists\":0}", "stats.invalid_value")]
    [InlineData("{\"goals\":100,\"assists\":0}", "stats.invalid_value")]
    public async Task ABadDeclaration_Is400(string body, string code)
    {
        await CompleteAsync(null);

        await Problem("PUT", Url("stats/mine"), _mert.Token, JsonDocument.Parse(body).RootElement, HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task HalfAScore_WhileCompleting_CompletesNothing()
    {
        await Problem("POST", Url("complete"), _ahmet.Token, new { scoreA = 3 }, HttpStatusCode.BadRequest, "stats.score_incomplete");

        using var match = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{_match}", _ahmet.Token));
        Assert.Equal("Started", match.RootElement.GetProperty("state").GetString());
    }

    [Fact]
    public async Task TheNotifications_GoToTheRightPeople()
    {
        await CompleteAsync(new { scoreA = 5, scoreB = 5 });
        Assert.Contains("StatsRequested", await _scene.NotificationTypesAsync(_mert.Token));
        Assert.DoesNotContain("StatsRequested", await _scene.NotificationTypesAsync(_ahmet.Token));

        await Ok("PUT", Url("stats/mine"), _mert.Token, new { goals = 3, assists = 0 });
        await Ok("PUT", Url("stats/mine"), _emre.Token, new { goals = 1, assists = 0 });
        Assert.Single(await _scene.NotificationTypesAsync(_ahmet.Token), t => t == "StatsAwaitingApproval");

        await Ok("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_mert.Id, (3, 0), (2, 0)));
        await Ok("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_emre.Id, (1, 0), (1, 0)));
        Assert.Contains("StatsCorrected", await _scene.NotificationTypesAsync(_mert.Token));
        Assert.DoesNotContain("StatsCorrected", await _scene.NotificationTypesAsync(_emre.Token));
    }

    [Fact]
    public async Task FriendsAreRanked_AHiddenProfileIsNot()
    {
        await CompleteAsync(new { scoreA = 9, scoreB = 9 });
        foreach (var (player, goals, assists) in new[] { (_ahmet, 1, 4), (_mert, 3, 0), (_emre, 3, 0), (_can, 8, 8) })
        {
            await Ok("PUT", Url("stats/mine"), player.Token, new { goals, assists });
        }

        await Ok("PUT", Url("score"), _ahmet.Token, new { scoreA = 20, scoreB = 20 });
        await Ok("PUT", Url("stats/approvals"), _ahmet.Token, new
        {
            players = new[] { (_ahmet.Id, 1, 4), (_mert.Id, 3, 0), (_emre.Id, 3, 0), (_can.Id, 8, 8) }
                .Select(p => new { playerId = p.Id, declaredGoals = p.Item2, declaredAssists = p.Item3, goals = p.Item2, assists = p.Item3 }),
        });
        await _scene.MakeFriendsAsync(_ahmet.Token, _mert.Token);
        await _scene.MakeFriendsAsync(_ahmet.Token, _emre.Token);
        await _scene.MakeFriendsAsync(_ahmet.Token, _can.Token);
        await HideProfileAsync(_can.Token);

        // Mert ve Emre eşit: aynı sıra, sonraki 3. Can gizli, Mert'in arkadaşı olmayan Emre onun listesinde yok.
        Assert.Equal([(1, "Emre D.", 3), (1, "Mert K.", 3), (3, "Ahmet Y.", 1)], await RankingAsync(_ahmet.Token, "Goals", "goals"));
        Assert.Equal([(1, "Ahmet Y.", 4), (2, "Emre D.", 0), (2, "Mert K.", 0)], await RankingAsync(_ahmet.Token, "Assists", "assists"));
        Assert.Equal([(1, "Mert K.", 3), (2, "Ahmet Y.", 1)], await RankingAsync(_mert.Token, "Goals", "goals"));

        using var profile = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/me/friends/{_mert.Id}", _ahmet.Token));
        Assert.Equal((3, 0), (profile.RootElement.GetProperty("goals").GetInt32(), profile.RootElement.GetProperty("assists").GetInt32()));
    }

    [Fact]
    public async Task MarkedAbsentAfterwards_TheGoalsLeaveTheTotals()
    {
        await CompleteAsync(new { scoreA = 5, scoreB = 5 });
        await Ok("PUT", Url("stats/mine"), _mert.Token, new { goals = 2, assists = 0 });
        await Ok("PUT", Url("stats/approvals"), _ahmet.Token, Approval(_mert.Id, (2, 0), (2, 0)));

        await Ok("PUT", Url("attendance"), _ahmet.Token, new { entries = new[] { new { playerId = _mert.Id, attendance = "Absent" } } });

        Assert.Equal((0, 0), await TotalsAsync(_mert.Token));
        using var stats = await StatsAsync(_can.Token);
        Assert.Empty(stats.RootElement.GetProperty("scorers").EnumerateArray());
    }

    [Fact]
    public async Task TwoApprovalsAtOnce_CannotPassTheScoreTogether()
    {
        await CompleteAsync(new { scoreA = 1, scoreB = 1 });
        using var sheet = await StatsAsync(_ahmet.Token);
        var team = sheet.RootElement.GetProperty("approvals").GetProperty("players").EnumerateArray()
            .GroupBy(p => p.GetProperty("team").GetString()).First(g => g.Count() == 2).Select(p => p.GetProperty("playerId").GetGuid()).ToList();
        foreach (var id in team)
        {
            await Ok("PUT", Url("stats/mine"), new[] { _ahmet, _mert, _emre, _can }.Single(p => p.Id == id).Token, new { goals = 1, assists = 0 });
        }

        var answers = await Task.WhenAll(team.Select(id =>
            _scene.SendAsync("PUT", Url("stats/approvals"), _ahmet.Token, Approval(id, (1, 0), (1, 0)))));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], answers.Select(a => a.StatusCode).Order());
    }

    private string Url(string action) => $"/api/matches/{_match}/{action}";

    private async Task CompleteAsync(object? score)
    {
        await Ok("POST", Url("complete"), _ahmet.Token, score);
        await Ok("PUT", Url("attendance"), _ahmet.Token, new
        {
            entries = new[] { _mert, _emre, _can }.Select(p => new { playerId = p.Id, attendance = "Present" }),
        });
    }

    private static object Approval(Guid playerId, (int Goals, int Assists) seen, (int Goals, int Assists) approved) => new
    {
        players = new[]
        {
            new { playerId, declaredGoals = seen.Goals, declaredAssists = seen.Assists, goals = approved.Goals, assists = approved.Assists },
        },
    };

    private async Task Ok(string method, string url, string token, object? body)
    {
        var response = await _scene.SendAsync(method, url, token, body);
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, $"{method} {url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task Problem(string method, string url, string? token, object? body, HttpStatusCode status, string code) =>
        (await MatchScenario.AssertProblemAsync(await _scene.SendAsync(method, url, token, body), status, code)).Dispose();

    private async Task<JsonDocument> StatsAsync(string token) =>
        await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", Url("stats"), token));

    private async Task<(int Goals, int Assists)> TotalsAsync(string token)
    {
        using var stats = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/stats", token));
        var totals = stats.RootElement.GetProperty("totals");
        return (totals.GetProperty("goals").GetInt32(), totals.GetProperty("assists").GetInt32());
    }

    private async Task<List<(int, string?, int)>> RankingAsync(string token, string by, string field)
    {
        using var ranking = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/me/friends/ranking?by={by}", token));
        return [.. ranking.RootElement.EnumerateArray()
            .Select(r => (r.GetProperty("rank").GetInt32(), r.GetProperty("displayName").GetString(), r.GetProperty(field).GetInt32()))];
    }

    private async Task HideProfileAsync(string token)
    {
        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", token));
        await Ok("PUT", "/api/me/profile", token, new
        {
            firstName = "Can", lastName = "Şahin", preferredPosition = "Forward", side = "Any",
            preferredDistrictId = me.RootElement.GetProperty("profile").GetProperty("district").GetProperty("id").GetInt32(),
            showProfileToFriends = false,
        });
    }

    private static (string?, int, int, bool) Scorer(JsonElement s) =>
        (s.GetProperty("displayName").GetString(), s.GetProperty("goals").GetInt32(), s.GetProperty("assists").GetInt32(), s.GetProperty("pending").GetBoolean());
}
