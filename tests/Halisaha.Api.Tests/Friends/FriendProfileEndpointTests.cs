using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26 (A6, B5): arkadaşın profili uçtan uca. Yalnızca arkadaşa; görünenler pozisyonlar, taraf, maç ve MVP sayısı, seviye
/// (puan yokken "henüz belli değil" = null). "Profilimi arkadaşlarıma gösterme" açıkken yalnızca ad.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FriendProfileEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private async Task<JsonDocument> ProfileAsync(string token, Guid friendId)
    {
        var response = await _scene.SendAsync("GET", $"/api/me/friends/{friendId}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    [Fact]
    public async Task OnlyAFriend_SeesIt_OthersGet404()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", $"/api/me/friends/{mert.UserId}", ahmet.Token), HttpStatusCode.NotFound, "friend.not_found");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", $"/api/me/friends/{Guid.NewGuid()}", ahmet.Token), HttpStatusCode.NotFound, "friend.not_found");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", $"/api/me/friends/{ahmet.UserId}", ahmet.Token), HttpStatusCode.NotFound, "friend.not_found");

        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        using var profile = await ProfileAsync(ahmet.Token, mert.UserId);
        var root = profile.RootElement;
        Assert.Equal(
            ["assists", "displayName", "goals", "hidden", "jersey", "level", "matches", "mvps", "position", "secondaryPosition", "side", "since", "userId"],
            root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(("Mert K.", false, "Forward", 0, 0, JsonValueKind.Null),
            (root.GetProperty("displayName").GetString(), root.GetProperty("hidden").GetBoolean(), root.GetProperty("position").GetString(),
             root.GetProperty("matches").GetInt32(), root.GetProperty("mvps").GetInt32(), root.GetProperty("level").ValueKind));
    }

    [Fact]
    public async Task HidingMyProfile_LeavesOnlyMyName()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        Assert.True(await ShowsToFriendsAsync(mert.Token));

        var hidden = await _scene.SendAsync("PUT", "/api/me/profile", mert.Token, new
        {
            firstName = "Mert", lastName = "Kaya", preferredPosition = "Forward", side = "Any",
            preferredDistrictId = await DistrictOfAsync(mert.Token), showProfileToFriends = false,
        });
        Assert.Equal(HttpStatusCode.NoContent, hidden.StatusCode);
        Assert.False(await ShowsToFriendsAsync(mert.Token));

        using var profile = await ProfileAsync(ahmet.Token, mert.UserId);
        var root = profile.RootElement;
        Assert.True(root.GetProperty("hidden").GetBoolean());
        Assert.Equal("Mert K.", root.GetProperty("displayName").GetString());
        foreach (var name in new[] { "position", "secondaryPosition", "side", "matches", "mvps", "level" })
        {
            Assert.Equal(JsonValueKind.Null, root.GetProperty(name).ValueKind);
        }

        // Gelmeyen alan değişmez (eski istemci).
        var unchanged = await _scene.SendAsync("PUT", "/api/me/profile", mert.Token, new
        {
            firstName = "Mert", lastName = "Kaya", preferredPosition = "Forward", side = "Any", preferredDistrictId = await DistrictOfAsync(mert.Token),
        });
        Assert.Equal(HttpStatusCode.NoContent, unchanged.StatusCode);
        Assert.False(await ShowsToFriendsAsync(mert.Token));
    }

    private async Task<bool> ShowsToFriendsAsync(string token)
    {
        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", token));
        return me.RootElement.GetProperty("profile").GetProperty("showProfileToFriends").GetBoolean();
    }

    private async Task<int> DistrictOfAsync(string token)
    {
        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", token));
        return me.RootElement.GetProperty("profile").GetProperty("district").GetProperty("id").GetInt32();
    }
}
