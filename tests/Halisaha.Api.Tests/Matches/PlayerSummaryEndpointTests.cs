using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Özet uçtan uca (Dilim 9, karar 2A ve 3A): Emre üç maç oynar, üç puan alır; yeni maça başvurunca Ahmet listede
/// özetini görür, Emre aynısını kendi /api/me'sinde görür. Kadroda özet yok.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlayerSummaryEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Koç");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task AfterThreeMatchesAndThreeScores_TheOrganizerAndEmreSeeTheSameSummary_TheRosterDoesNot()
    {
        // Maç 1: Ahmet 4, Mert 5 verir. Maç 2: Ahmet 3 verir. Maç 3: puan yok. Ortalama (4 + 5 + 3) / 3 = 4,0; 3 maçın 3'ü.
        await PlayedMatchAsync((_ahmet.Token, 4), (_mert.Token, 5));
        await PlayedMatchAsync((_ahmet.Token, 3));
        await PlayedMatchAsync();

        var next = await _scene.CreateMatchAsync(_ahmet.Token);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{next}/applications", _emre.Token)).StatusCode);

        using var list = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{next}/requests", _ahmet.Token));
        var player = Assert.Single(list.RootElement.EnumerateArray()).GetProperty("player");
        Assert.Equal((4.0, 3), (player.GetProperty("rating").GetProperty("average").GetDouble(), player.GetProperty("rating").GetProperty("count").GetInt32()));
        Assert.Equal((3, 3), (player.GetProperty("reliability").GetProperty("present").GetInt32(), player.GetProperty("reliability").GetProperty("total").GetInt32()));

        using var me = await ReadOk(await _scene.SendAsync("GET", "/api/me", _emre.Token));
        var profile = me.RootElement.GetProperty("profile");
        Assert.Equal(player.GetProperty("rating").GetRawText(), profile.GetProperty("rating").GetRawText());
        Assert.Equal(player.GetProperty("reliability").GetRawText(), profile.GetProperty("reliability").GetRawText());

        using var roster = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{next}/roster", _mert.Token));
        Assert.DoesNotContain("rating", roster.RootElement.GetRawText()); // kadroda özet yok (karar 2A)
    }

    /// <summary>Ahmet açar, Mert ve Emre katılır, oynanır, ikisi de "geldi"; verilen puanlar Emre'ye.</summary>
    private async Task PlayedMatchAsync(params (string RaterToken, int Score)[] scoresForEmre)
    {
        var matchId = await _scene.CreateMatchAsync(_ahmet.Token, type: "WithOpponent"); // herkes aynı takımda (N22-7)
        await _scene.JoinAsync(matchId, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(matchId, _ahmet.Token, _emre.Token);
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/complete", _ahmet.Token)).StatusCode);
        var attendance = await _scene.SendAsync("PUT", $"/api/matches/{matchId}/attendance", _ahmet.Token, new
        {
            entries = new object[] { new { playerId = _mert.Id, attendance = "Present" }, new { playerId = _emre.Id, attendance = "Present" } },
        });
        Assert.Equal(HttpStatusCode.NoContent, attendance.StatusCode);

        foreach (var (raterToken, score) in scoresForEmre)
        {
            var rated = await _scene.SendAsync("POST", $"/api/matches/{matchId}/ratings", raterToken, new { rateeId = _emre.Id, score, attributes = RatingEndpointTests.Field(score) });
            Assert.Equal(HttpStatusCode.Created, rated.StatusCode);
        }

        _scene.Clock.Advance(TimeSpan.FromHours(1));
    }

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
