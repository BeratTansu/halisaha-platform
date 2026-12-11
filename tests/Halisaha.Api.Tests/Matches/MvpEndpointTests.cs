using System.Net;
using System.Text.Json;
using Halisaha.Api.Notifications;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Commands.Mvp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Maçın oyuncusu uçtan uca (Dilim 22, N22-8): puan sayfasında oylama, <c>POST …/mvp-vote</c>, herkes oy verince açıklanma,
/// 48 saatte açıklayan iş, maç detayında sonuç, kazanana bildirim ve kadroda \"maç · MVP\" (tercihe bağlı).
/// Ahmet organizatör; Mert ve Emre kadroda; üçü de \"geldi\".
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MvpEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Koç");
        _matchId = await _scene.CreateMatchAsync(_ahmet.Token);
        await _scene.JoinAsync(_matchId, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(_matchId, _ahmet.Token, _emre.Token);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task TheSheetOffersBothTeams_TheLastVoteAnnounces_TheWinnerIsTold_AndTheDetailShowsIt()
    {
        await PlayAsync();

        using (var sheet = await ReadOk(await Sheet(_emre.Token)))
        {
            var mvp = sheet.RootElement.GetProperty("mvp");
            Assert.True(mvp.GetProperty("canVote").GetBoolean());
            Assert.Equal("Ahmet Y.", mvp.GetProperty("organizerName").GetString());
            Assert.Equal(["Ahmet Y.", "Mert K."], mvp.GetProperty("candidates").EnumerateArray().Select(c => c.GetProperty("displayName").GetString()));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await Vote(_ahmet.Token, new { playerId = _emre.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Vote(_mert.Token, new { playerId = _emre.Id })).StatusCode);
        using (var before = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", _mert.Token)))
        {
            Assert.Equal(JsonValueKind.Null, before.RootElement.GetProperty("mvp").ValueKind); // Emre oy vermedi
        }

        Assert.Equal(HttpStatusCode.NoContent, (await Vote(_emre.Token, new { playerId = _mert.Id })).StatusCode);

        using var detail = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", _mert.Token));
        Assert.Equal("""{"winners":[{"displayName":"Emre K.","isGuest":false}]}""", detail.RootElement.GetProperty("mvp").GetRawText());
        using var notifications = await ReadOk(await _scene.SendAsync("GET", "/api/me/notifications", _emre.Token));
        var told = notifications.RootElement.EnumerateArray().Single(n => n.GetProperty("type").GetString() == "MvpAwarded");
        Assert.Equal(JsonValueKind.Null, told.GetProperty("actorName").ValueKind);
        using var after = await ReadOk(await Sheet(_mert.Token));
        Assert.False(after.RootElement.GetProperty("mvp").GetProperty("canVote").GetBoolean());
        Assert.Equal(_emre.Id, after.RootElement.GetProperty("mvp").GetProperty("myVote").GetProperty("playerId").GetGuid());
    }

    [Fact]
    public async Task Errors_Self400_NoCandidate400_Twice409_Outsider403_Anonymous401_BeforeCompletion409()
    {
        await MatchScenario.AssertProblemAsync(await Vote(_mert.Token, new { playerId = _emre.Id }), HttpStatusCode.Conflict, "mvp.match_not_completed");
        await PlayAsync();
        var (_, stranger) = await _scene.RegisterAsync("Selin", "Ak");

        await MatchScenario.AssertProblemAsync(await Vote(_mert.Token, new { playerId = _mert.Id }), HttpStatusCode.BadRequest, "mvp.self_vote");
        await MatchScenario.AssertProblemAsync(await Vote(_mert.Token, new { }), HttpStatusCode.BadRequest, "validation.failed");
        await MatchScenario.AssertProblemAsync(await Vote(stranger, new { playerId = _emre.Id }), HttpStatusCode.Forbidden, "mvp.not_participant");
        await MatchScenario.AssertProblemAsync(await Vote(null, new { playerId = _emre.Id }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        Assert.Equal(HttpStatusCode.NoContent, (await Vote(_mert.Token, new { playerId = _emre.Id })).StatusCode);
        await MatchScenario.AssertProblemAsync(await Vote(_mert.Token, new { playerId = _ahmet.Id }), HttpStatusCode.Conflict, "mvp.already_voted");
    }

    [Fact]
    public async Task After48Hours_TheJobAnnounces_WithFewerThanThreeVotesThereIsNoMvp()
    {
        await PlayAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await Vote(_mert.Token, new { playerId = _emre.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Vote(_emre.Token, new { playerId = _mert.Id })).StatusCode);

        _scene.Clock.Advance(TimeSpan.FromHours(48) + TimeSpan.FromMinutes(1));
        await MatchScenario.AssertProblemAsync(await Vote(_ahmet.Token, new { playerId = _emre.Id }), HttpStatusCode.Conflict, "mvp.voting_closed");
        await using (var scope = _scene.Services.CreateAsyncScope())
        {
            Assert.True(await scope.ServiceProvider.GetRequiredService<RevealDueMvpsHandler>().HandleAsync(CancellationToken.None) >= 1);
        }

        using var detail = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", _ahmet.Token));
        Assert.Equal("""{"winners":[]}""", detail.RootElement.GetProperty("mvp").GetRawText());
    }

    [Fact]
    public async Task TheMatchRecord_ShowsOnTheRosterOnlyWhenThePlayerChoosesIt()
    {
        await PlayAsync();
        using (var roster = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{_matchId}/roster", _mert.Token)))
        {
            Assert.DoesNotContain("\"record\"", roster.RootElement.GetRawText());
        }

        var update = await _scene.SendAsync("PUT", "/api/me/profile", _emre.Token, new
        {
            firstName = "Emre", lastName = "Koç", preferredPosition = "Forward", side = "Any", preferredDistrictId = fixture.SeededDistrictId,
            showMatchRecord = true,
        });
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        using var me = await ReadOk(await _scene.SendAsync("GET", "/api/me", _emre.Token));
        Assert.Equal("""{"showOnRoster":true,"matches":1,"mvps":0}""", me.RootElement.GetProperty("profile").GetProperty("matchRecord").GetRawText());
        using var after = await ReadOk(await _scene.SendAsync("GET", $"/api/matches/{_matchId}/roster", _mert.Token));
        var players = after.RootElement.GetProperty("players").EnumerateArray().ToList();
        var emre = Assert.Single(players, p => p.TryGetProperty("record", out _));
        Assert.Equal("Emre K.", emre.GetProperty("displayName").GetString());
        Assert.Equal("""{"matches":1,"mvps":0}""", emre.GetProperty("record").GetRawText());
    }

    [Fact]
    public void TheRevealJob_RunsByDefault_AndTheTestHostTurnsItOff()
    {
        using var enabled = fixture.CreateFactory(builder => builder.UseSetting(MvpRevealService.EnabledSetting, "true"));

        Assert.Contains(enabled.Services.GetServices<IHostedService>(), service => service is MvpRevealService);
        Assert.DoesNotContain(fixture.Factory.Services.GetServices<IHostedService>(), service => service is MvpRevealService);
    }

    private async Task PlayAsync()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", _ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", $"/api/matches/{_matchId}/attendance", _ahmet.Token, new
        {
            entries = new object[] { new { playerId = _mert.Id, attendance = "Present" }, new { playerId = _emre.Id, attendance = "Present" } },
        })).StatusCode);
    }

    private Task<HttpResponseMessage> Vote(string? token, object body) =>
        _scene.SendAsync("POST", $"/api/matches/{_matchId}/mvp-vote", token, body);

    private Task<HttpResponseMessage> Sheet(string token) =>
        _scene.SendAsync("GET", $"/api/matches/{_matchId}/ratings/mine", token);

    private static async Task<JsonDocument> ReadOk(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
