using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Maçlarım uçtan uca (Dilim 10): maç başlayana kadar yaklaşanda, başlayınca geçmişte; geçmişte herkes yalnızca kendi
/// yoklamasını görür (G3); cevapsız davet "MissedInvitation" olur; başkasının maçı görünmez.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MyMatchesEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Anonymous_Is401()
    {
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", "/api/me/matches", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData("?when=all", "when")]
    [InlineData("?pageSize=51", "pageSize")]
    public async Task BadQuery_Is400(string query, string field)
    {
        var mert = await _scene.RegisterAsync("Mert", "Kaya");

        using var problem = await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/me/matches{query}", mert.Token), HttpStatusCode.BadRequest, "validation.failed");
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task UpcomingUntilKickOff_ThenPast_WithOnlyMyOwnAttendance_AndAnUnansweredInvitationIsMissed()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var can = await _scene.RegisterAsync("Can", "Demir");

        var match = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(match, ahmet.Token, mert.Token);
        await _scene.JoinAsync(match, ahmet.Token, can.Token);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{match}/invitations", ahmet.Token,
            new { playerCode = await CodeOfAsync(emre.Token) })).StatusCode); // Emre cevap vermez

        using (var upcoming = await Read("upcoming", mert.Token))
        {
            Assert.Equal(["hasMore", "items", "page", "pageSize"], upcoming.RootElement.EnumerateObject().Select(p => p.Name).Order());
            var only = Assert.Single(upcoming.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(["kind", "match", "myAttendance", "pendingApplications"], only.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(0, only.GetProperty("pendingApplications").GetInt32()); // Mert oyuncu: organizatör değil
            Assert.Equal(["districtName", "id", "missingPlayers", "organizer", "squad", "startsAt", "state", "venueName"],
                only.GetProperty("match").EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(("Player", match, "Ahmet Y.", "Open", 11, JsonValueKind.Null), Summary(only));
        }

        using (var organizerView = await Read("upcoming", ahmet.Token))
        {
            Assert.Equal("Organizer", Assert.Single(organizerView.RootElement.GetProperty("items").EnumerateArray()).GetProperty("kind").GetString());
        }

        using (var emreUpcoming = await Read("upcoming", emre.Token))
        {
            Assert.Empty(emreUpcoming.RootElement.GetProperty("items").EnumerateArray()); // davet kadro değil: gelen kutusunda
        }

        await PlayAsync(match, ahmet.Token, (mert.UserId, "Absent"), (can.UserId, "Present"));

        using (var mertUpcoming = await Read("upcoming", mert.Token))
        {
            Assert.Empty(mertUpcoming.RootElement.GetProperty("items").EnumerateArray());
        }

        using (var mertPast = await Read("past", mert.Token))
        {
            var only = Assert.Single(mertPast.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(("Player", match, "Ahmet Y.", "Completed", 11, JsonValueKind.String), Summary(only));
            Assert.Equal("Absent", only.GetProperty("myAttendance").GetString()); // Can "geldi"; Mert yalnızca kendininkini görür
        }

        using (var emrePast = await Read("past", emre.Token))
        {
            var only = Assert.Single(emrePast.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(("MissedInvitation", match, "Ahmet Y.", "Completed", 11, JsonValueKind.Null), Summary(only));
        }

        var stranger = await _scene.RegisterAsync("Kerem", "Ak");
        using var strangerPast = await Read("past", stranger.Token);
        Assert.Empty(strangerPast.RootElement.GetProperty("items").EnumerateArray());
    }

    private async Task PlayAsync(Guid matchId, string organizerToken, params (Guid PlayerId, string Attendance)[] entries)
    {
        _scene.Clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/complete", organizerToken)).StatusCode);
        var attendance = await _scene.SendAsync("PUT", $"/api/matches/{matchId}/attendance", organizerToken, new
        {
            entries = entries.Select(e => new { playerId = e.PlayerId, attendance = e.Attendance }).ToArray(),
        });
        Assert.Equal(HttpStatusCode.NoContent, attendance.StatusCode);
    }

    private static (string?, Guid, string?, string?, int, JsonValueKind) Summary(JsonElement item)
    {
        var match = item.GetProperty("match");
        return (item.GetProperty("kind").GetString(), match.GetProperty("id").GetGuid(), match.GetProperty("organizer").GetString(),
            match.GetProperty("state").GetString(), match.GetProperty("missingPlayers").GetInt32(), item.GetProperty("myAttendance").ValueKind);
    }

    private async Task<JsonDocument> Read(string when, string token)
    {
        var response = await _scene.SendAsync("GET", $"/api/me/matches?when={when}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    private async Task<string> CodeOfAsync(string token)
    {
        using var me = await ReadUrl("/api/me", token);
        return me.RootElement.GetProperty("profile").GetProperty("playerCode").GetString()!;
    }

    private async Task<JsonDocument> ReadUrl(string url, string token)
    {
        var response = await _scene.SendAsync("GET", url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }
}
