using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26 (V5 A, V1 B): Ara'daki ve "Sana uygun"daki kartta "Mert bu maçta" bilgisi; sekme rozeti için açık istek sayısı.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class FriendsOnCardsEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task SearchCard_SaysWhichFriendIsInTheMatch_AndHowMany()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Demir");
        var can = await _scene.RegisterAsync("Can", "Tekin");
        await _scene.MakeFriendsAsync(can.Token, mert.Token);
        await _scene.MakeFriendsAsync(can.Token, emre.Token);
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, mert.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, emre.Token);

        var card = await CardAsync(can.Token, matchId);
        Assert.Equal(("Emre D.", 2), (card.GetProperty("friends").GetProperty("firstName").GetString(), card.GetProperty("friends").GetProperty("count").GetInt32()));

        // Arkadaşı olmayan için alan boş.
        Assert.Equal(JsonValueKind.Null, (await CardAsync(ahmet.Token, matchId)).GetProperty("friends").ValueKind);
    }

    [Fact]
    public async Task TheBadge_CountsOpenIncomingRequests()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.SendFriendRequestAsync(mert.Token, ahmet.Token);

        Assert.Equal((1, 1), await CountsAsync(ahmet.Token));
        Assert.Equal((0, 0), await CountsAsync(mert.Token));

        _scene.Clock.Advance(TimeSpan.FromDays(90));
        Assert.Equal(0, (await CountsAsync(ahmet.Token)).FriendRequests);
    }

    private async Task<(int Notifications, int FriendRequests)> CountsAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/notifications/unread-count", token));
        return (json.RootElement.GetProperty("count").GetInt32(), json.RootElement.GetProperty("friendRequests").GetInt32());
    }

    private async Task<JsonElement> CardAsync(string token, Guid matchId)
    {
        var response = await _scene.SendAsync("POST", "/api/matches/search", token, new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == matchId).Clone();
    }
}
