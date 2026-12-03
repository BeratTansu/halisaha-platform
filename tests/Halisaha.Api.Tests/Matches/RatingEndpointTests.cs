using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Puan uçtan uca (Dilim 9): yalnızca "geldi" olanlar arasında, 7 gün, bir kez; çift tıklama yarışı unique index'te
/// durur; puan sayfası yalnızca kendi verdiğin puanı gösterir (G4).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RatingEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private (Guid Id, string Token) _can;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Koç");
        _can = await _scene.RegisterAsync("Can", "Demir");
        _matchId = await _scene.CreateMatchAsync(_ahmet.Token);
        foreach (var player in new[] { _mert, _emre, _can })
        {
            await _scene.JoinAsync(_matchId, _ahmet.Token, player.Token);
        }
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Anonymous_Is401_OnBothEndpoints()
    {
        await MatchScenario.AssertProblemAsync(await Rate(token: null, _ahmet.Id, 4), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await Sheet(token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task Mert_SeesOnlyPresentPlayers_Rates201_ThenSeesHisScore_AndASecondTryIs409()
    {
        await PlayAsync();

        using (var before = await ReadOk(await Sheet(_mert.Token)))
        {
            Assert.True(before.RootElement.GetProperty("canRate").GetBoolean());
            Assert.Equal([(_ahmet.Id, (int?)null), (_emre.Id, null)], Players(before)); // Can "gelmedi": listede yok
        }

        var created = await Rate(_mert.Token, _ahmet.Id, 4);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Null(created.Headers.Location);
        using (var after = await ReadOk(await Sheet(_mert.Token)))
        {
            Assert.Equal([(_ahmet.Id, (int?)4), (_emre.Id, null)], Players(after));
        }

        await MatchScenario.AssertProblemAsync(await Rate(_mert.Token, _ahmet.Id, 5), HttpStatusCode.Conflict, "rating.already_rated");
    }

    [Fact]
    public async Task EachSheetShowsOnlyTheScoresItsOwnerGave_NeitherTheRatedNorAThirdPlayerSeesMertsScore()
    {
        await PlayAsync();
        Assert.Equal(HttpStatusCode.Created, (await Rate(_mert.Token, _ahmet.Id, 2)).StatusCode);

        using var ahmetSheet = await ReadOk(await Sheet(_ahmet.Token));
        using var emreSheet = await ReadOk(await Sheet(_emre.Token));

        // G4: Mert'in Ahmet'e verdiği 2, ne Ahmet'in ne de Emre'nin sayfasında. Emre'nin Ahmet satırı onun kendi puanı: boş.
        Assert.Equal([(_mert.Id, (int?)null), (_emre.Id, null)], Players(ahmetSheet));
        Assert.Equal([(_ahmet.Id, (int?)null), (_mert.Id, null)], Players(emreSheet));
    }

    [Fact]
    public async Task AbsentPlayers_CannotRateOrBeRated_AndAnOutsiderIs403()
    {
        await PlayAsync();
        var (_, outsider) = await _scene.RegisterAsync("Selin", "Ak");

        await MatchScenario.AssertProblemAsync(await Rate(_can.Token, _ahmet.Id, 4), HttpStatusCode.Conflict, "rating.rater_not_present");
        await MatchScenario.AssertProblemAsync(await Rate(_mert.Token, _can.Id, 1), HttpStatusCode.Conflict, "rating.ratee_not_present");
        using (var canSheet = await ReadOk(await Sheet(_can.Token)))
        {
            Assert.False(canSheet.RootElement.GetProperty("canRate").GetBoolean());
            Assert.Empty(canSheet.RootElement.GetProperty("players").EnumerateArray());
        }

        await MatchScenario.AssertProblemAsync(await Rate(outsider, _ahmet.Id, 4), HttpStatusCode.Forbidden, "rating.not_participant");
        await MatchScenario.AssertProblemAsync(await Sheet(outsider), HttpStatusCode.Forbidden, "rating.not_participant");
    }

    [Fact]
    public async Task BadShapes_Are400_AndAnUnknownMatchIs404()
    {
        await PlayAsync();

        await MatchScenario.AssertProblemAsync(await Rate(_mert.Token, _ahmet.Id, 6), HttpStatusCode.BadRequest, "rating.invalid_score");
        await MatchScenario.AssertProblemAsync(await Rate(_mert.Token, _mert.Id, 5), HttpStatusCode.BadRequest, "rating.self_rating");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{_matchId}/ratings", _mert.Token, new { rateeId = _ahmet.Id }),
            HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{Guid.NewGuid()}/ratings", _mert.Token, new { rateeId = _ahmet.Id, score = 4 }),
            HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task BeforeCompletion409_AfterSevenDays409_AndTheSheetSaysSo()
    {
        await MatchScenario.AssertProblemAsync(await Rate(_mert.Token, _ahmet.Id, 4), HttpStatusCode.Conflict, "rating.match_not_completed");

        await PlayAsync();
        _scene.Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        await MatchScenario.AssertProblemAsync(await Rate(_mert.Token, _ahmet.Id, 4), HttpStatusCode.Conflict, "rating.window_closed");
        using var sheet = await ReadOk(await Sheet(_mert.Token));
        Assert.False(sheet.RootElement.GetProperty("canRate").GetBoolean());
    }

    [Fact]
    public async Task DoubleClick_TwoRatingsSentTogether_OneIs201_TheOtherIs409_AndOneIsStored()
    {
        await PlayAsync();

        var responses = await Task.WhenAll(Rate(_mert.Token, _ahmet.Id, 4), Rate(_mert.Token, _ahmet.Id, 4));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        await MatchScenario.AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "rating.already_rated");
        Assert.Equal(1, await _scene.QueryAsync(context => context.Ratings.CountAsync(r => r.MatchId == _matchId && r.RaterId == _mert.Id)));
    }

    /// <summary>Maç oynanır: Ahmet tamamlar, Mert ve Emre "geldi", Can "gelmedi".</summary>
    private async Task PlayAsync()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", _ahmet.Token)).StatusCode);
        var attendance = await _scene.SendAsync("PUT", $"/api/matches/{_matchId}/attendance", _ahmet.Token, new
        {
            entries = new object[]
            {
                new { playerId = _mert.Id, attendance = "Present" },
                new { playerId = _emre.Id, attendance = "Present" },
                new { playerId = _can.Id, attendance = "Absent" },
            },
        });
        Assert.Equal(HttpStatusCode.NoContent, attendance.StatusCode);
    }

    private Task<HttpResponseMessage> Rate(string? token, Guid rateeId, int score) =>
        _scene.SendAsync("POST", $"/api/matches/{_matchId}/ratings", token, new { rateeId, score });

    private Task<HttpResponseMessage> Sheet(string? token) =>
        _scene.SendAsync("GET", $"/api/matches/{_matchId}/ratings/mine", token);

    private static List<(Guid, int?)> Players(JsonDocument sheet) =>
        [.. sheet.RootElement.GetProperty("players").EnumerateArray().Select(p => (
            p.GetProperty("playerId").GetGuid(),
            p.GetProperty("myScore").ValueKind == JsonValueKind.Null ? (int?)null : p.GetProperty("myScore").GetInt32()))];

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
