using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Bildirimler uçtan uca (Dilim 21): olayı yapan uç bildirimi aynı istekte yazar; herkes yalnızca kendininkini görür ve okur;
/// okundu "şu ana kadar" demek, sonradan geleni okumuş saymaz; hesap silmeden doğan iptal normal iptal gibi gelir.
/// Ahmet organizatör, Mert ve Emre oyuncu.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class NotificationsEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Theory]
    [InlineData("GET", "/api/me/notifications")]
    [InlineData("GET", "/api/me/notifications/unread-count")]
    [InlineData("POST", "/api/me/notifications/read")]
    public async Task Anonymous_Is401(string method, string url)
    {
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync(method, url, token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task AnApplication_ReachesTheOrganizerOnly_WithShapeNamesAndMatch()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);

        await ApplyAsync(matchId, mert.Token);

        using (var list = await ListAsync(ahmet.Token))
        {
            var only = Assert.Single(list.RootElement.EnumerateArray());
            Assert.Equal(
                ["actorId", "actorName", "createdAt", "id", "isRead", "matchId", "matchStartsAt", "squadId", "squadName", "type", "venueName"],
                only.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(
                ("ApplicationReceived", "Mert K.", matchId, false),
                (only.GetProperty("type").GetString(), only.GetProperty("actorName").GetString(), only.GetProperty("matchId").GetGuid(), only.GetProperty("isRead").GetBoolean()));
            Assert.StartsWith("Saha ", only.GetProperty("venueName").GetString());
            // Dilim 26: aktörün Id'si yalnızca arkadaşlık olaylarında; maç olayında eskisi gibi çıkmaz.
            Assert.Equal(System.Text.Json.JsonValueKind.Null, only.GetProperty("actorId").ValueKind);
        }

        Assert.Equal(1, await UnreadAsync(ahmet.Token));
        Assert.Equal(0, await UnreadAsync(mert.Token)); // kendi işi bildirilmez
        using var mertsList = await ListAsync(mert.Token);
        Assert.Empty(mertsList.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task AcceptRemoveAndCancel_EachReachTheRightPlayer_NewestFirst()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token); // Mert'e "kabul"
        await _scene.JoinAsync(matchId, ahmet.Token, emre.Token);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/matches/{matchId}/participants/{mert.UserId}", ahmet.Token)).StatusCode);
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/cancel", ahmet.Token)).StatusCode);

        using (var mertsList = await ListAsync(mert.Token))
        {
            Assert.Equal(["RemovedFromRoster", "ApplicationAccepted"], Types(mertsList)); // çıkarılmıştı: iptal ona gelmez
            Assert.All(mertsList.RootElement.EnumerateArray(), n => Assert.Equal("Ahmet Y.", n.GetProperty("actorName").GetString()));
        }

        using var emresList = await ListAsync(emre.Token);
        Assert.Equal(["MatchCancelled", "ApplicationAccepted"], Types(emresList));

        using var ahmetsList = await ListAsync(ahmet.Token);
        Assert.Equal(["ApplicationReceived", "ApplicationReceived"], Types(ahmetsList));
    }

    [Fact]
    public async Task MarkRead_TouchesOnlyMine_UpToTheGivenTime_AndIsRepeatable()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await ApplyAsync(matchId, mert.Token);
        DateTimeOffset seen;
        using (var list = await ListAsync(ahmet.Token))
        {
            seen = list.RootElement[0].GetProperty("createdAt").GetDateTimeOffset();
        }

        _scene.Clock.Advance(TimeSpan.FromMinutes(1));
        await ApplyAsync(matchId, emre.Token); // Ahmet listeyi açtıktan sonra geldi

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/notifications/read", mert.Token)).StatusCode);
        Assert.Equal(2, await UnreadAsync(ahmet.Token)); // Mert'in "okudum"u Ahmet'inkine dokunmaz

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/notifications/read", ahmet.Token, new { upTo = seen })).StatusCode);
        Assert.Equal(1, await UnreadAsync(ahmet.Token)); // Emre'ninki görülmedi
        using (var list = await ListAsync(ahmet.Token))
        {
            Assert.Equal([false, true], list.RootElement.EnumerateArray().Select(n => n.GetProperty("isRead").GetBoolean()));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/notifications/read", ahmet.Token, new { upTo = seen.AddYears(1) })).StatusCode);
        Assert.Equal(0, await UnreadAsync(ahmet.Token)); // gelecek "şu an"a iner
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/notifications/read", ahmet.Token)).StatusCode);
        Assert.Equal(0, await UnreadAsync(ahmet.Token));
    }

    [Fact]
    public async Task MarkRead_WithANonDateUpTo_Is400()
    {
        var mert = await _scene.RegisterAsync("Mert", "Kaya");

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", "/api/me/notifications/read", mert.Token, new { upTo = "dün" }), HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public async Task OlderThanThirtyDays_IsNeitherListedNorCounted()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await ApplyAsync(matchId, mert.Token);

        _scene.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1));

        Assert.Equal(0, await UnreadAsync(ahmet.Token));
        using var list = await ListAsync(ahmet.Token);
        Assert.Empty(list.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task WhenTheOrganizerDeletesHisAccount_ThePlayersHearOfTheCancellation_FromAnAnonymousName()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/deletion", ahmet.Token, new { password = "halisaha1" })).StatusCode);

        using var list = await ListAsync(mert.Token);
        var latest = list.RootElement[0];
        Assert.Equal(("MatchCancelled", "Silinmiş oyuncu"), (latest.GetProperty("type").GetString(), latest.GetProperty("actorName").GetString()));
        Assert.Equal(0, await _scene.QueryAsync(context => Task.FromResult(context.Notifications.Count(n => n.RecipientUserId == ahmet.UserId))));
    }

    private async Task ApplyAsync(Guid matchId, string token) =>
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/applications", token)).StatusCode);

    private async Task<JsonDocument> ListAsync(string token)
    {
        var response = await _scene.SendAsync("GET", "/api/me/notifications", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    private async Task<int> UnreadAsync(string token)
    {
        var response = await _scene.SendAsync("GET", "/api/me/notifications/unread-count", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("count").GetInt32();
    }

    private static List<string?> Types(JsonDocument list) =>
        [.. list.RootElement.EnumerateArray().Select(n => n.GetProperty("type").GetString())];
}
