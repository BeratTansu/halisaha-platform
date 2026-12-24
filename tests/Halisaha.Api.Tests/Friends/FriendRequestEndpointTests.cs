using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26, arkadaşlık istekleri uçtan uca. Ahmet koduyla Mert'e istek atar; Emre üçüncü kişi. Kabul bildirimli, ret sessiz
/// ("Sonuçlanmadı" 7 gün, 30 gün bekleme), geri çekme beklemesiz, karşılıklı istek arkadaşlık, başkasının isteği 404.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FriendRequestEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Theory]
    [InlineData("GET", "/api/me/friends")]
    [InlineData("GET", "/api/me/friend-requests")]
    [InlineData("POST", "/api/me/friend-requests")]
    [InlineData("POST", "/api/me/friend-requests/00000000-0000-0000-0000-000000000001/accept")]
    [InlineData("DELETE", "/api/me/friends/00000000-0000-0000-0000-000000000001")]
    public async Task Anonymous_Is401(string method, string url) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.SendAsync(method, url, null, method == "POST" ? new { code = "X" } : null)).StatusCode);

    [Fact]
    public async Task Request_Accept_MakesFriendsBothWays_AndTellsBothAtTheRightMoment()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");

        var sent = await _scene.RequestFriendAsync(ahmet.Token, await _scene.CodeOfAsync(mert.Token));
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        Guid requestId;
        using (var json = await MatchScenario.ReadJsonAsync(sent))
        {
            Assert.Equal((mert.UserId, "Mert K.", false),
                (json.RootElement.GetProperty("playerId").GetGuid(), json.RootElement.GetProperty("displayName").GetString(),
                 json.RootElement.GetProperty("becameFriends").GetBoolean()));
            requestId = json.RootElement.GetProperty("requestId").GetGuid();
        }

        using (var mertsRequests = await _scene.FriendRequestsAsync(mert.Token))
        {
            var incoming = Assert.Single(mertsRequests.RootElement.GetProperty("incoming").EnumerateArray());
            Assert.Equal((requestId, ahmet.UserId, "Ahmet Y.", "Forward"),
                (incoming.GetProperty("id").GetGuid(), incoming.GetProperty("senderId").GetGuid(),
                 incoming.GetProperty("senderName").GetString(), incoming.GetProperty("senderPosition").GetString()));
        }

        using (var ahmetsRequests = await _scene.FriendRequestsAsync(ahmet.Token))
        {
            var outgoing = Assert.Single(ahmetsRequests.RootElement.GetProperty("outgoing").EnumerateArray());
            Assert.Equal(("Mert K.", "Pending"), (outgoing.GetProperty("recipientName").GetString(), outgoing.GetProperty("state").GetString()));
        }

        Assert.Equal(["FriendRequestReceived"], await _scene.NotificationTypesAsync(mert.Token));
        Assert.Empty(await _scene.NotificationTypesAsync(ahmet.Token));

        _scene.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/accept", mert.Token)).StatusCode);

        Assert.Equal([mert.UserId], await _scene.FriendIdsAsync(ahmet.Token));
        Assert.Equal([ahmet.UserId], await _scene.FriendIdsAsync(mert.Token));
        Assert.Equal(["FriendRequestAccepted"], await _scene.NotificationTypesAsync(ahmet.Token));
        using (var bothEmpty = await _scene.FriendRequestsAsync(ahmet.Token))
        {
            Assert.Empty(bothEmpty.RootElement.GetProperty("outgoing").EnumerateArray());
        }

        // Bildirim maçsız ve arkadaşın profiline götürür.
        var list = await _scene.SendAsync("GET", "/api/me/notifications", ahmet.Token);
        using var notifications = await MatchScenario.ReadJsonAsync(list);
        var accepted = Assert.Single(notifications.RootElement.EnumerateArray());
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null, mert.UserId, "Mert K."),
            (accepted.GetProperty("matchId").ValueKind, accepted.GetProperty("venueName").ValueKind,
             accepted.GetProperty("actorId").GetGuid(), accepted.GetProperty("actorName").GetString()));
    }

    [Fact]
    public async Task TheFriendList_ShowsShortNameAndPosition()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);

        var response = await _scene.SendAsync("GET", "/api/me/friends", ahmet.Token);
        using var json = await MatchScenario.ReadJsonAsync(response);
        var friend = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(["displayName", "jersey", "position", "since", "userId"], friend.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(("Mert K.", "Forward"), (friend.GetProperty("displayName").GetString(), friend.GetProperty("position").GetString()));
    }

    [Fact]
    public async Task AskingSomeoneWhoAlreadyAskedYou_MakesFriendsAtOnce()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.SendFriendRequestAsync(mert.Token, ahmet.Token);

        var response = await _scene.RequestFriendAsync(ahmet.Token, await _scene.CodeOfAsync(mert.Token));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        Assert.True(json.RootElement.GetProperty("becameFriends").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("requestId").ValueKind);
        Assert.Equal([ahmet.UserId], await _scene.FriendIdsAsync(mert.Token));
        using var requests = await _scene.FriendRequestsAsync(mert.Token);
        Assert.Empty(requests.RootElement.GetProperty("outgoing").EnumerateArray());
        Assert.Contains("FriendRequestAccepted", await _scene.NotificationTypesAsync(mert.Token));
    }

    [Fact]
    public async Task CrossingRequests_AtTheSameMoment_EndAsOneFriendship()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var (ahmetsCode, mertsCode) = (await _scene.CodeOfAsync(ahmet.Token), await _scene.CodeOfAsync(mert.Token));

        var responses = await Task.WhenAll(_scene.RequestFriendAsync(ahmet.Token, mertsCode), _scene.RequestFriendAsync(mert.Token, ahmetsCode));

        // Çift kilidi sırayla çalıştırır: biri istek atar (201), öteki onu kabul etmiş olur (200).
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], responses.Select(r => r.StatusCode).Order());
        Assert.Equal([mert.UserId], await _scene.FriendIdsAsync(ahmet.Token));
        using var requests = await _scene.FriendRequestsAsync(ahmet.Token);
        Assert.Empty(requests.RootElement.GetProperty("incoming").EnumerateArray());
        Assert.Empty(requests.RootElement.GetProperty("outgoing").EnumerateArray());
    }

    [Fact]
    public async Task Reject_IsSilent_ShowsUnresolvedForSevenDays_AndWaitsThirtyDays()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var mertsCode = await _scene.CodeOfAsync(mert.Token);
        var requestId = await _scene.SendFriendRequestAsync(ahmet.Token, mert.Token);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/reject", mert.Token)).StatusCode);

        Assert.Empty(await _scene.NotificationTypesAsync(ahmet.Token));
        Assert.Empty(await _scene.FriendIdsAsync(ahmet.Token));
        Assert.Equal("Unresolved", await OutgoingStateAsync(ahmet.Token));
        using (var mertsRequests = await _scene.FriendRequestsAsync(mert.Token))
        {
            Assert.Empty(mertsRequests.RootElement.GetProperty("incoming").EnumerateArray());
        }

        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(ahmet.Token, mertsCode), HttpStatusCode.Conflict, "friend.request_unavailable");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/withdraw", ahmet.Token), HttpStatusCode.NotFound, "friend.request_not_found");

        _scene.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Null(await OutgoingStateAsync(ahmet.Token));

        _scene.Clock.Advance(TimeSpan.FromDays(23));
        Assert.Equal(HttpStatusCode.Created, (await _scene.RequestFriendAsync(ahmet.Token, mertsCode)).StatusCode);
        Assert.Equal("Pending", await OutgoingStateAsync(ahmet.Token));
    }

    [Fact]
    public async Task Withdraw_RemovesTheRequest_AndYouCanAskAgainAtOnce()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var requestId = await _scene.SendFriendRequestAsync(ahmet.Token, mert.Token);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/withdraw", mert.Token), HttpStatusCode.NotFound, "friend.request_not_found");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/withdraw", ahmet.Token)).StatusCode);

        Assert.Null(await OutgoingStateAsync(ahmet.Token));
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/accept", mert.Token), HttpStatusCode.NotFound, "friend.request_not_found");
        Assert.Equal(HttpStatusCode.Created, (await _scene.RequestFriendAsync(ahmet.Token, await _scene.CodeOfAsync(mert.Token))).StatusCode);
    }

    [Fact]
    public async Task OnlyTheRecipient_CanAnswer_AndAnExpiredRequestIsGone()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Demir");
        var requestId = await _scene.SendFriendRequestAsync(ahmet.Token, mert.Token);

        foreach (var token in new[] { ahmet.Token, emre.Token })
        {
            await MatchScenario.AssertProblemAsync(
                await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/accept", token), HttpStatusCode.NotFound, "friend.request_not_found");
        }

        _scene.Clock.Advance(TimeSpan.FromDays(90));
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/accept", mert.Token), HttpStatusCode.NotFound, "friend.request_not_found");
        Assert.Equal("Unresolved", await OutgoingStateAsync(ahmet.Token));
    }

    [Fact]
    public async Task Errors_Self_BadCode_UnknownCode_Twice_AlreadyFriends()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Demir");

        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(ahmet.Token, await _scene.CodeOfAsync(ahmet.Token)), HttpStatusCode.BadRequest, "friend.self");
        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(ahmet.Token, "abc"), HttpStatusCode.BadRequest, "player.invalid_code");
        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(ahmet.Token, "HS-2222-2222"), HttpStatusCode.NotFound, "player.not_found");

        await _scene.SendFriendRequestAsync(ahmet.Token, emre.Token);
        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(ahmet.Token, await _scene.CodeOfAsync(emre.Token)), HttpStatusCode.Conflict, "friend.request_pending");

        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(mert.Token, await _scene.CodeOfAsync(ahmet.Token)), HttpStatusCode.Conflict, "friend.already_friends");
    }

    [Fact]
    public async Task AnAdminWithoutAProfile_CannotSend()
    {
        var admin = await _scene.RegisterAsync("Ayşe", "Admin");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.QueryAsync(async context =>
        {
            // Admin hesabının profili yok (create-admin); burada profili silinmiş hesap gibi davranılır.
            var profile = context.PlayerProfiles.Single(p => p.UserId == admin.UserId);
            context.PlayerProfiles.Remove(profile);
            return await context.SaveChangesAsync();
        });

        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(admin.Token, await _scene.CodeOfAsync(mert.Token)), HttpStatusCode.Forbidden, "profile.required");
    }

    [Fact]
    public async Task RemovingAFriend_IsSilent_AndASecondRemoveIs404()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        var before = (await _scene.NotificationTypesAsync(mert.Token)).Count;

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/me/friends/{mert.UserId}", ahmet.Token)).StatusCode);

        Assert.Empty(await _scene.FriendIdsAsync(mert.Token));
        Assert.Equal(before, (await _scene.NotificationTypesAsync(mert.Token)).Count);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("DELETE", $"/api/me/friends/{mert.UserId}", ahmet.Token), HttpStatusCode.NotFound, "friend.not_found");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("DELETE", $"/api/me/friends/{ahmet.UserId}", ahmet.Token), HttpStatusCode.NotFound, "friend.not_found");
        // Çıkarmadan sonra yeniden istek beklemesiz (çıkarma bir ret değil).
        Assert.Equal(HttpStatusCode.Created, (await _scene.RequestFriendAsync(mert.Token, await _scene.CodeOfAsync(ahmet.Token))).StatusCode);
    }

    private async Task<string?> OutgoingStateAsync(string token)
    {
        using var json = await _scene.FriendRequestsAsync(token);
        return json.RootElement.GetProperty("outgoing").EnumerateArray().Select(r => r.GetProperty("state").GetString()).SingleOrDefault();
    }
}
