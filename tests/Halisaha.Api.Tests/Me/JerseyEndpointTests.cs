using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary><c>PUT /api/me/jersey</c> uçtan uca (Dilim 29): kendi forman; kadrodaki ve arkadaş listesindeki herkes görür.</summary>
[Collection(ApiCollection.Name)]
public sealed class JerseyEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _ahmet = null!;
    private string _mert = null!;
    private Guid _mertId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task ANewPlayer_HasNoJersey() => Assert.Equal(JsonValueKind.Null, (await MyJerseyAsync()).ValueKind);

    [Fact]
    public async Task Choosing_Is204_AndTheProfileTheRosterAndFriendsShowIt()
    {
        await _scene.MakeFriendsAsync(_ahmet, _mert);
        var match = await _scene.CreateMatchAsync(_ahmet);
        await _scene.JoinAsync(match, _ahmet, _mert);

        Assert.Equal(HttpStatusCode.NoContent, (await Put(_mert, new { color = "Turquoise", number = 9 })).StatusCode);

        AssertJersey(await MyJerseyAsync());
        using var roster = await ReadAsync($"/api/matches/{match}/roster");
        var players = roster.RootElement.GetProperty("players").EnumerateArray().ToList();
        AssertJersey(players.Single(p => p.GetProperty("displayName").GetString() == "Mert K.").GetProperty("jersey"));
        Assert.Equal(JsonValueKind.Null, players.Single(p => p.GetProperty("displayName").GetString() == "Ahmet Y.").GetProperty("jersey").ValueKind);
        using var friends = await ReadAsync("/api/me/friends");
        AssertJersey(friends.RootElement.EnumerateArray().Single().GetProperty("jersey"));
        using var profile = await ReadAsync($"/api/me/friends/{_mertId}");
        AssertJersey(profile.RootElement.GetProperty("jersey"));
    }

    [Fact]
    public async Task TwoNulls_TakeItOff()
    {
        await Put(_mert, new { color = "Red", number = 10 });

        Assert.Equal(HttpStatusCode.NoContent, (await Put(_mert, new { color = (string?)null, number = (int?)null })).StatusCode);

        Assert.Equal(JsonValueKind.Null, (await MyJerseyAsync()).ValueKind);
    }

    [Theory]
    [InlineData("Red", null, "profile.jersey_incomplete")]
    [InlineData(null, 10, "profile.jersey_incomplete")]
    [InlineData("Red", 0, "profile.invalid_jersey_number")]
    [InlineData("Red", 100, "profile.invalid_jersey_number")]
    [InlineData("Gold", 7, "validation.failed")]
    public async Task ABadChoice_Is400_AndTheOldOneStays(string? color, int? number, string code)
    {
        await Put(_mert, new { color = "Turquoise", number = 9 });

        (await MatchScenario.AssertProblemAsync(await Put(_mert, new { color, number }), HttpStatusCode.BadRequest, code)).Dispose();

        AssertJersey(await MyJerseyAsync());
    }

    [Fact]
    public async Task Anonymous_Is401() =>
        (await MatchScenario.AssertProblemAsync(await Put(null, new { color = "Red", number = 7 }), HttpStatusCode.Unauthorized, "auth.unauthenticated")).Dispose();

    private Task<HttpResponseMessage> Put(string? token, object body) => _scene.SendAsync("PUT", "/api/me/jersey", token, body);

    private async Task<JsonDocument> ReadAsync(string url) => await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", url, _ahmet));

    private async Task<JsonElement> MyJerseyAsync()
    {
        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", _mert));
        return me.RootElement.GetProperty("profile").GetProperty("jersey").Clone();
    }

    private static void AssertJersey(JsonElement jersey) =>
        Assert.Equal(("Turquoise", 9), (jersey.GetProperty("color").GetString(), jersey.GetProperty("number").GetInt32()));
}
