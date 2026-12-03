using System.Net;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Maçı tamamlama uçtan uca (Dilim 9): erişim politikası (yalnızca organizatör), zaman penceresi (başlama anı →
/// başlama + 7 gün), organizatörün kendiliğinden "geldi" olması ve tamamlanmış maçın donması.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MatchCompletionEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private Guid _ahmetId;
    private string _ahmet = null!;
    private string _mert = null!;
    private Guid _mertId;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_ahmetId, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
        _matchId = await _scene.CreateMatchAsync(_ahmet);
        await _scene.JoinAsync(_matchId, _ahmet, _mert);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Complete_AfterKickOff_Is204_TheDetailSaysCompleted_AndOnlyTheOrganizerIsPresent()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(3)); // maç bir saat sonra başlıyordu: iki saattir oynanıyor

        var response = await Complete(_ahmet);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var detail = await SceneJson($"/api/matches/{_matchId}", _mert);
        Assert.Equal("Completed", detail.RootElement.GetProperty("state").GetString());
        var attendance = await AttendanceAsync();
        Assert.Equal(Attendance.Present, attendance[_ahmetId]);
        Assert.Equal(Attendance.NotRecorded, attendance[_mertId]); // Mert'i yoklama işaretler (commit 2), tamamlama değil
    }

    [Fact]
    public async Task Complete_BeforeKickOff_Is409NotStarted()
    {
        await MatchScenario.AssertProblemAsync(await Complete(_ahmet), HttpStatusCode.Conflict, "match.not_started");
    }

    [Fact]
    public async Task Complete_AfterSevenDays_Is409WindowClosed_AndTheMatchStaysWithoutResult()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        await MatchScenario.AssertProblemAsync(await Complete(_ahmet), HttpStatusCode.Conflict, "match.completion_window_closed");
        using var detail = await SceneJson($"/api/matches/{_matchId}", _ahmet);
        Assert.Equal("WithoutResult", detail.RootElement.GetProperty("state").GetString());
    }

    [Fact]
    public async Task Complete_ByAPlayer_Is403_UnknownMatchIs404_Anonymous401()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(2));

        await MatchScenario.AssertProblemAsync(await Complete(_mert), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{Guid.NewGuid()}/complete", _ahmet), HttpStatusCode.NotFound, "match.not_found");
        await MatchScenario.AssertProblemAsync(await Complete(token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        Assert.Equal(MatchStatus.Open, await StatusAsync());
    }

    [Fact]
    public async Task Complete_Twice_Is409_AndACancelledMatchCannotBeCompleted()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await Complete(_ahmet)).StatusCode);
        await MatchScenario.AssertProblemAsync(await Complete(_ahmet), HttpStatusCode.Conflict, "match.not_open");

        var other = await _scene.CreateMatchAsync(_ahmet); // saate göre 1 saat sonra başlıyor
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{other}/cancel", _ahmet)).StatusCode);
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{other}/complete", _ahmet), HttpStatusCode.Conflict, "match.not_open");
    }

    [Fact]
    public async Task ACompletedMatchIsFrozen_NobodyLeaves_CapacityDoesNotChange()
    {
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await Complete(_ahmet)).StatusCode);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{_matchId}/leave", _mert), HttpStatusCode.Conflict, "match.not_open");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/matches/{_matchId}/capacity", _ahmet, new { capacity = 10, externalPlayerCount = 0 }),
            HttpStatusCode.Conflict, "match.not_open");
    }

    private Task<HttpResponseMessage> Complete(string? token) =>
        _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", token);

    private async Task<System.Text.Json.JsonDocument> SceneJson(string url, string token)
    {
        var response = await _scene.SendAsync("GET", url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    private Task<Dictionary<Guid, Attendance>> AttendanceAsync() => _scene.QueryAsync(context =>
        context.Set<MatchParticipation>().Where(p => p.MatchId == _matchId).ToDictionaryAsync(p => p.PlayerId, p => p.Attendance));

    private Task<MatchStatus> StatusAsync() => _scene.QueryAsync(context =>
        context.Matches.Where(m => m.Id == _matchId).Select(m => m.Status).SingleAsync());
}
