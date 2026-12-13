using System.Net;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26 (A7, B4, B8): engel uçtan uca. Engel iki yönde istek, davet ve bağlantıyı kapatır, arkadaşlığı ve bekleyen davetleri
/// bitirir, kimseye söylenmez; aynı maçta oynamayı engellemez. Kaldırmak arkadaşlığı geri getirmez.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class BlockEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private Task<HttpResponseMessage> BlockAsync(string token, Guid userId) =>
        _scene.SendAsync("POST", "/api/me/blocks", token, new { userId });

    private async Task<List<Guid>> BlockedIdsAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/blocks", token));
        return json.RootElement.EnumerateArray().Select(b => b.GetProperty("userId").GetGuid()).ToList();
    }

    private Task<HttpResponseMessage> InviteByCodeAsync(Guid matchId, string organizerToken, string playerCode) =>
        _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", organizerToken, new { playerCode });

    [Fact]
    public async Task Blocking_EndsTheFriendship_Silently_AndClosesRequestsAndLinksBothWays()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        var link = await LinkAsync(ahmet.Token);
        var mertsNotifications = (await _scene.NotificationTypesAsync(mert.Token)).Count;

        Assert.Equal(HttpStatusCode.NoContent, (await BlockAsync(ahmet.Token, mert.UserId)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await BlockAsync(ahmet.Token, mert.UserId)).StatusCode); // tekrar zararsız

        Assert.Empty(await _scene.FriendIdsAsync(mert.Token));
        Assert.Equal([mert.UserId], await BlockedIdsAsync(ahmet.Token));
        Assert.Empty(await BlockedIdsAsync(mert.Token)); // engellenen hiçbir listede görmez
        Assert.Equal(mertsNotifications, (await _scene.NotificationTypesAsync(mert.Token)).Count);

        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(mert.Token, await _scene.CodeOfAsync(ahmet.Token)), HttpStatusCode.Conflict, "friend.request_unavailable");
        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(ahmet.Token, await _scene.CodeOfAsync(mert.Token)), HttpStatusCode.Conflict, "friend.request_unavailable");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", $"/api/friend-links/{link}", mert.Token), HttpStatusCode.NotFound, "friend.link_invalid");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", $"/api/friend-links/{link}/accept", mert.Token), HttpStatusCode.NotFound, "friend.link_invalid");
        Assert.Equal(HttpStatusCode.OK, (await _scene.SendAsync("GET", $"/api/friend-links/{link}", null)).StatusCode); // girişsiz kimse bilinmez
    }

    [Fact]
    public async Task Blocking_RemovesOpenRequests_InBothDirections()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.SendFriendRequestAsync(mert.Token, ahmet.Token);

        Assert.Equal(HttpStatusCode.NoContent, (await BlockAsync(ahmet.Token, mert.UserId)).StatusCode);

        using var ahmets = await _scene.FriendRequestsAsync(ahmet.Token);
        Assert.Empty(ahmets.RootElement.GetProperty("incoming").EnumerateArray());
        using var merts = await _scene.FriendRequestsAsync(mert.Token);
        Assert.Empty(merts.RootElement.GetProperty("outgoing").EnumerateArray());
    }

    [Fact]
    public async Task Blocking_WithdrawsPendingInvitations_AndStopsNewOnes_ButNotPlayingTogether()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var ahmetsMatch = await _scene.CreateMatchAsync(ahmet.Token);
        var mertsMatch = await _scene.CreateMatchAsync(mert.Token);
        Assert.Equal(HttpStatusCode.Created, (await InviteByCodeAsync(ahmetsMatch, ahmet.Token, await _scene.CodeOfAsync(mert.Token))).StatusCode);
        Assert.Equal(1, await InvitationCountAsync(mert.Token));

        // Engelleyen Mert: Ahmet'in ona davetini geri çeker, Ahmet de artık davet edemez; Mert de Ahmet'i davet edemez.
        Assert.Equal(HttpStatusCode.NoContent, (await BlockAsync(mert.Token, ahmet.UserId)).StatusCode);

        Assert.Equal(0, await InvitationCountAsync(mert.Token));
        await MatchScenario.AssertProblemAsync(await InviteByCodeAsync(ahmetsMatch, ahmet.Token, await _scene.CodeOfAsync(mert.Token)), HttpStatusCode.Conflict, "invitation.unavailable");
        await MatchScenario.AssertProblemAsync(await InviteByCodeAsync(mertsMatch, mert.Token, await _scene.CodeOfAsync(ahmet.Token)), HttpStatusCode.Conflict, "invitation.unavailable");

        // A7: aynı maçta oynamak serbest.
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{ahmetsMatch}/applications", mert.Token)).StatusCode);
    }

    [Fact]
    public async Task Unblocking_DoesNotBringTheFriendshipBack_ButOpensTheWay()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        await BlockAsync(ahmet.Token, mert.UserId);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/me/blocks/{mert.UserId}", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/me/blocks/{mert.UserId}", ahmet.Token)).StatusCode);

        Assert.Empty(await BlockedIdsAsync(ahmet.Token));
        Assert.Empty(await _scene.FriendIdsAsync(ahmet.Token));
        Assert.Equal(HttpStatusCode.Created, (await _scene.RequestFriendAsync(mert.Token, await _scene.CodeOfAsync(ahmet.Token))).StatusCode);
    }

    [Fact]
    public async Task Errors_Self_Unknown()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");

        await MatchScenario.AssertProblemAsync(await BlockAsync(ahmet.Token, ahmet.UserId), HttpStatusCode.BadRequest, "block.self");
        await MatchScenario.AssertProblemAsync(await BlockAsync(ahmet.Token, Guid.NewGuid()), HttpStatusCode.NotFound, "player.not_found");
    }

    [Fact]
    public async Task AFriend_CanBeInvitedById_AndAppearsInTheFriendsPool()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var emre = await _scene.RegisterAsync("Emre", "Demir");
        var can = await _scene.RegisterAsync("Can", "Tekin");
        await _scene.MakeFriendsAsync(ahmet.Token, emre.Token);
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);

        using (var friends = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/invite-suggestions?pool=Friends", ahmet.Token)))
        {
            var only = Assert.Single(friends.RootElement.EnumerateArray());
            Assert.Equal(emre.UserId, only.GetProperty("playerId").GetGuid());
        }

        using (var teammates = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/invite-suggestions", ahmet.Token)))
        {
            Assert.Empty(teammates.RootElement.EnumerateArray()); // birlikte oynamadılar
        }

        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", ahmet.Token, new { playerId = emre.UserId })).StatusCode);
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", ahmet.Token, new { playerId = can.UserId }), HttpStatusCode.Forbidden, "invitation.not_teammate");

        using var after = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/invite-suggestions?pool=Friends", ahmet.Token));
        Assert.Empty(after.RootElement.EnumerateArray()); // davet edilen düşer (Dilim 20 kuralı)
    }

    private async Task<string> LinkAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("POST", "/api/me/friend-link", token));
        return json.RootElement.GetProperty("token").GetString()!;
    }

    private async Task<int> InvitationCountAsync(string token)
    {
        var response = await _scene.SendAsync("GET", "/api/me/invitations", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetArrayLength();
    }
}
