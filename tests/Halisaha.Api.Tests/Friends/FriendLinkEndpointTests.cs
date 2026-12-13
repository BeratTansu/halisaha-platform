using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26, davet bağlantısı uçtan uca. Ahmet bağlantı açar; Mert girişsiz önizler, giriş yapıp tek dokunuşla arkadaş olur.
/// Yenisi eskisini, iptal ve 7 gün her belirteci geçersiz kılar; hepsi aynı 404.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FriendLinkEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private async Task<string> CreateLinkAsync(string token)
    {
        var response = await _scene.SendAsync("POST", "/api/me/friend-link", token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("token").GetString()!;
    }

    private Task<HttpResponseMessage> PreviewAsync(string link, string? token = null) =>
        _scene.SendAsync("GET", $"/api/friend-links/{link}", token);

    private Task<HttpResponseMessage> AcceptAsync(string link, string token) =>
        _scene.SendAsync("POST", $"/api/friend-links/{link}/accept", token);

    [Fact]
    public async Task Link_PreviewWithoutSignIn_AcceptOnce_FriendsAndTheOwnerIsTold()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var link = await CreateLinkAsync(ahmet.Token);

        var preview = await PreviewAsync(link);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using (var json = await MatchScenario.ReadJsonAsync(preview))
        {
            Assert.Equal(["expiresAt", "ownerName"], json.RootElement.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal("Ahmet Y.", json.RootElement.GetProperty("ownerName").GetString());
            Assert.Equal(_scene.Clock.GetUtcNow().AddDays(7), json.RootElement.GetProperty("expiresAt").GetDateTimeOffset());
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.SendAsync("POST", $"/api/friend-links/{link}/accept", null)).StatusCode);
        Assert.Empty(await _scene.FriendIdsAsync(mert.Token)); // önizleme hiçbir şey yazmaz

        var accepted = await AcceptAsync(link, mert.Token);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using (var json = await MatchScenario.ReadJsonAsync(accepted))
        {
            Assert.Equal((ahmet.UserId, "Ahmet Y.", false),
                (json.RootElement.GetProperty("friendId").GetGuid(), json.RootElement.GetProperty("displayName").GetString(),
                 json.RootElement.GetProperty("alreadyFriends").GetBoolean()));
        }

        Assert.Equal([ahmet.UserId], await _scene.FriendIdsAsync(mert.Token));
        Assert.Equal(["FriendLinkJoined"], await _scene.NotificationTypesAsync(ahmet.Token));
        Assert.Empty(await _scene.NotificationTypesAsync(mert.Token));

        // İkinci dokunuş zararsız; sayaç bir kez.
        using (var again = await MatchScenario.ReadJsonAsync(await AcceptAsync(link, mert.Token)))
        {
            Assert.True(again.RootElement.GetProperty("alreadyFriends").GetBoolean());
        }

        Assert.Equal(1, await JoinedCountAsync(ahmet.Token));
    }

    [Fact]
    public async Task MyLink_IsReadableAgain_AndTheReissuedTokenWorksToo()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", "/api/me/friend-link", ahmet.Token)).StatusCode);
        await CreateLinkAsync(ahmet.Token);

        var mine = await _scene.SendAsync("GET", "/api/me/friend-link", ahmet.Token);
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(mine);
        var reissued = json.RootElement.GetProperty("token").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(reissued, mert.Token)).StatusCode);
    }

    [Fact]
    public async Task ANewLink_KillsTheOld_RevokeKillsAll_SevenDaysKillsAll()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var first = await CreateLinkAsync(ahmet.Token);
        var second = await CreateLinkAsync(ahmet.Token);

        await MatchScenario.AssertProblemAsync(await PreviewAsync(first), HttpStatusCode.NotFound, "friend.link_invalid");
        await MatchScenario.AssertProblemAsync(await AcceptAsync(first, mert.Token), HttpStatusCode.NotFound, "friend.link_invalid");
        Assert.Equal(HttpStatusCode.OK, (await PreviewAsync(second)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", "/api/me/friend-link", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", "/api/me/friend-link", ahmet.Token)).StatusCode);
        await MatchScenario.AssertProblemAsync(await PreviewAsync(second), HttpStatusCode.NotFound, "friend.link_invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", "/api/me/friend-link", ahmet.Token)).StatusCode);

        var third = await CreateLinkAsync(ahmet.Token);
        _scene.Clock.Advance(TimeSpan.FromDays(7));
        await MatchScenario.AssertProblemAsync(await PreviewAsync(third), HttpStatusCode.NotFound, "friend.link_invalid");
        await MatchScenario.AssertProblemAsync(await AcceptAsync(third, mert.Token), HttpStatusCode.NotFound, "friend.link_invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", "/api/me/friend-link", ahmet.Token)).StatusCode);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("CfDJ8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task AForgedToken_IsInvalid(string forged)
    {
        var mert = await _scene.RegisterAsync("Mert", "Kaya");

        await MatchScenario.AssertProblemAsync(await PreviewAsync(forged), HttpStatusCode.NotFound, "friend.link_invalid");
        await MatchScenario.AssertProblemAsync(await AcceptAsync(forged, mert.Token), HttpStatusCode.NotFound, "friend.link_invalid");
    }

    [Fact]
    public async Task YourOwnLink_IsSelf()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var link = await CreateLinkAsync(ahmet.Token);

        await MatchScenario.AssertProblemAsync(await AcceptAsync(link, ahmet.Token), HttpStatusCode.BadRequest, "friend.self");
    }

    [Fact]
    public async Task JoiningByLink_ClearsOpenRequestsOfThePair_AndIgnoresTheThirtyDayWait()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var rejected = await _scene.SendFriendRequestAsync(mert.Token, ahmet.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/me/friend-requests/{rejected}/reject", ahmet.Token)).StatusCode);
        await _scene.SendFriendRequestAsync(ahmet.Token, mert.Token);

        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(await CreateLinkAsync(ahmet.Token), mert.Token)).StatusCode);

        using var requests = await _scene.FriendRequestsAsync(mert.Token);
        Assert.Empty(requests.RootElement.GetProperty("incoming").EnumerateArray());
        Assert.Equal([ahmet.UserId], await _scene.FriendIdsAsync(mert.Token));
    }

    [Fact]
    public async Task PreviewAndAccept_ShareAnIpQuota()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var link = await CreateLinkAsync(ahmet.Token);
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:FriendLink:PermitLimit", "2"));
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/friend-links/{link}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/friend-links/{link}")).StatusCode);
        await MatchScenario.AssertProblemAsync(await client.GetAsync($"/api/friend-links/{link}"), HttpStatusCode.TooManyRequests, "system.rate_limited");
        await MatchScenario.AssertProblemAsync(await client.PostAsync($"/api/friend-links/{link}/accept", null), HttpStatusCode.TooManyRequests, "system.rate_limited");
    }

    private async Task<int> JoinedCountAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/friend-link", token));
        return json.RootElement.GetProperty("joinedCount").GetInt32();
    }
}
