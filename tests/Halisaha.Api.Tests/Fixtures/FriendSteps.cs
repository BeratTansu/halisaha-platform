using System.Net;
using System.Text.Json;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>Dilim 26 testlerinin ortak adımları: kod, istek, kabul, arkadaş listesi; hepsi gerçek uçlardan.</summary>
public static class FriendSteps
{
    public static async Task<string> CodeOfAsync(this MatchScenario scene, string token)
    {
        var response = await scene.SendAsync("GET", "/api/me", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("profile").GetProperty("playerCode").GetString()!;
    }

    public static Task<HttpResponseMessage> RequestFriendAsync(this MatchScenario scene, string token, string code) =>
        scene.SendAsync("POST", "/api/me/friend-requests", token, new { code });

    /// <summary>İstek gönderir (201 beklenir) ve isteğin Id'sini döner.</summary>
    public static async Task<Guid> SendFriendRequestAsync(this MatchScenario scene, string fromToken, string toToken)
    {
        var response = await scene.RequestFriendAsync(fromToken, await scene.CodeOfAsync(toToken));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("requestId").GetGuid();
    }

    /// <summary>İkisini arkadaş yapar: istek + kabul.</summary>
    public static async Task MakeFriendsAsync(this MatchScenario scene, string firstToken, string secondToken)
    {
        var requestId = await scene.SendFriendRequestAsync(firstToken, secondToken);
        var accepted = await scene.SendAsync("POST", $"/api/me/friend-requests/{requestId}/accept", secondToken);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    public static async Task<List<Guid>> FriendIdsAsync(this MatchScenario scene, string token)
    {
        var response = await scene.SendAsync("GET", "/api/me/friends", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.EnumerateArray().Select(f => f.GetProperty("userId").GetGuid()).ToList();
    }

    public static async Task<JsonDocument> FriendRequestsAsync(this MatchScenario scene, string token)
    {
        var response = await scene.SendAsync("GET", "/api/me/friend-requests", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await MatchScenario.ReadJsonAsync(response);
    }

    public static async Task<List<string>> NotificationTypesAsync(this MatchScenario scene, string token)
    {
        var response = await scene.SendAsync("GET", "/api/me/notifications", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.EnumerateArray().Select(n => n.GetProperty("type").GetString()!).ToList();
    }
}
