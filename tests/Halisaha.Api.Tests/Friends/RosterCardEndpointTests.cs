using System.Net;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26 Parti 2, kadro kartı uçtan uca: Ahmet ile Mert aynı maçta. Kadroda Mert'in satırında katılım var (Id yok); Ahmet ondan istek
/// gönderir ve bildirir. Kadroda olmayan Emre katılımı bilse de bir şey yapamaz.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RosterCardEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private async Task<System.Text.Json.JsonElement> RowAsync(Guid matchId, string token, int index)
    {
        using var roster = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", token));
        return roster.RootElement.GetProperty("players")[index].Clone();
    }

    [Fact]
    public async Task FromTheRosterCard_AhmetSendsARequest_ThenReports()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Can");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token);

        var mertsRow = await RowAsync(matchId, ahmet.Token, 1);
        var ownRow = await RowAsync(matchId, ahmet.Token, 0);
        var spot = mertsRow.GetProperty("participationId").GetGuid();
        Assert.Equal(System.Text.Json.JsonValueKind.Null, ownRow.GetProperty("participationId").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await RowAsync(matchId, emre.Token, 1)).GetProperty("participationId").ValueKind);
        Assert.False(mertsRow.GetProperty("friendRequestSent").GetBoolean());

        var card = $"/api/matches/{matchId}/participants/{spot}";
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", $"{card}/friend-request", emre.Token), HttpStatusCode.NotFound, "participant.not_found");

        var sent = await _scene.SendAsync("POST", $"{card}/friend-request", ahmet.Token);
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        using (var body = await MatchScenario.ReadJsonAsync(sent))
        {
            Assert.Equal(("Mert K.", false), (body.RootElement.GetProperty("displayName").GetString(), body.RootElement.GetProperty("becameFriends").GetBoolean()));
            Assert.False(body.RootElement.TryGetProperty("playerId", out _)); // Id verilmez
        }

        Assert.True((await RowAsync(matchId, ahmet.Token, 1)).GetProperty("friendRequestSent").GetBoolean());
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", $"{card}/friend-request", ahmet.Token), HttpStatusCode.Conflict, "friend.request_pending");
        Assert.Contains("FriendRequestReceived", await _scene.NotificationTypesAsync(mert.Token));

        // Mert, Ahmet'in satırından istek atınca arkadaş olurlar (200); Ahmet'in kartında artık "Profilini gör".
        var ahmetsSpot = (await RowAsync(matchId, mert.Token, 0)).GetProperty("participationId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/participants/{ahmetsSpot}/friend-request", mert.Token)).StatusCode);
        Assert.Equal(mert.UserId, (await RowAsync(matchId, ahmet.Token, 1)).GetProperty("friendId").GetGuid());

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"{card}/report", emre.Token, new { reason = "Harassment" }), HttpStatusCode.NotFound, "participant.not_found");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"{card}/report", ahmet.Token, new { reason = "Harassment", note = "Hakaret." })).StatusCode);
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"{card}/report", ahmet.Token, new { reason = "Other" }), HttpStatusCode.Conflict, "report.already_open");
        Assert.DoesNotContain(mert.UserId, await _scene.FriendIdsAsync(ahmet.Token)); // bildir = engelle: arkadaşlık bitti
    }

    [Fact]
    public async Task FromTheRosterCard_BlockingIsSilent_AndTheyStayOnTheRoster()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Can");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token);
        var spot = (await RowAsync(matchId, ahmet.Token, 1)).GetProperty("participationId").GetGuid();

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{matchId}/participants/{spot}/block", emre.Token), HttpStatusCode.NotFound, "participant.not_found");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/participants/{spot}/block", ahmet.Token)).StatusCode);

        using var blocks = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/blocks", ahmet.Token));
        Assert.Equal(mert.UserId, blocks.RootElement[0].GetProperty("userId").GetGuid());
        Assert.Equal("Mert K.", (await RowAsync(matchId, ahmet.Token, 1)).GetProperty("displayName").GetString()); // kadroda kalır (A7)
    }

    [Fact]
    public async Task ReportingFromAnOldMatch_Is403()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token);
        var spot = (await RowAsync(matchId, ahmet.Token, 1)).GetProperty("participationId").GetGuid();

        _scene.Clock.Advance(TimeSpan.FromDays(31)); // maç 30 günden eski (B6)

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{matchId}/participants/{spot}/report", ahmet.Token, new { reason = "NoShow" }),
            HttpStatusCode.Forbidden, "report.not_allowed");
    }
}
