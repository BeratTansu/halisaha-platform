using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Dilim 16 uçtan uca: <c>DELETE /api/matches/{id}/participants/{playerId}</c>. Yer boşalır, çıkarılan maç sayfasında bunu
/// görür ve yeniden başvuramaz; organizatör davet edebilir. Erişim politikası: yalnızca organizatör, maç başlamadan.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RemoveFromRosterEndpointTests(ApiFixture fixture) : IAsyncLifetime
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

        _matchId = await _scene.CreateMatchAsync(_ahmet, teamSize: 7);
        await _scene.JoinAsync(_matchId, _ahmet, _mert);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Removed_MertSeesIt_CannotApply_TheOrganizerCanInviteHim()
    {
        using var before = await MatchAsync(_ahmet);
        var missingBefore = before.RootElement.GetProperty("missingPlayers").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, (await RemoveAsync(_ahmet, _mertId)).StatusCode);

        using var after = await MatchAsync(_mert);
        Assert.Equal(missingBefore + 1, after.RootElement.GetProperty("missingPlayers").GetInt32());
        var viewer = after.RootElement.GetProperty("viewer");
        Assert.Equal("Removed", viewer.GetProperty("relation").GetString());
        Assert.Equal(0, viewer.GetProperty("actions").GetArrayLength());

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{_matchId}/applications", _mert), HttpStatusCode.Conflict, "request.removed_before");

        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", _mert));
        var code = me.RootElement.GetProperty("profile").GetProperty("playerCode").GetString();
        Assert.Equal(HttpStatusCode.Created,
            (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/invitations", _ahmet, new { playerCode = code })).StatusCode);
    }

    [Fact]
    public async Task AccessPolicy_401_403_404_409()
    {
        await MatchScenario.AssertProblemAsync(await RemoveAsync(null, _mertId), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await RemoveAsync(_mert, _ahmetId), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await RemoveAsync(_deniz, _mertId), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await RemoveAsync(_ahmet, Guid.NewGuid()), HttpStatusCode.NotFound, "match.participant_not_found");
        await MatchScenario.AssertProblemAsync(await RemoveAsync(_ahmet, _ahmetId), HttpStatusCode.Conflict, "match.organizer_cannot_be_removed");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("DELETE", $"/api/matches/{Guid.NewGuid()}/participants/{_mertId}", _ahmet), HttpStatusCode.NotFound, "match.not_found");

        _scene.Clock.Advance(TimeSpan.FromHours(2));
        await MatchScenario.AssertProblemAsync(await RemoveAsync(_ahmet, _mertId), HttpStatusCode.Conflict, "match.started");
    }

    private Task<HttpResponseMessage> RemoveAsync(string? token, Guid playerId) =>
        _scene.SendAsync("DELETE", $"/api/matches/{_matchId}/participants/{playerId}", token);

    private async Task<JsonDocument> MatchAsync(string token)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{_matchId}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
