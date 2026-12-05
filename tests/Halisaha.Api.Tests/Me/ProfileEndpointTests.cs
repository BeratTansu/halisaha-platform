using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Me;

/// <summary><c>PUT /api/me/profile</c> uçtan uca (Dilim 17, K1/K2): 204, sonra <c>GET /api/me</c> ve kadro yeni hâli gösterir.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProfileEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private Guid _mertId;
    private string _mert = null!;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private object Body(string first = "Mert Can", string last = "Demir", string position = "Goalkeeper", int level = 5, int? district = null) =>
        new { firstName = first, lastName = last, preferredPosition = position, skillLevel = level, preferredDistrictId = district ?? fixture.SeededDistrictId };

    [Fact]
    public async Task Put_Is204_AndMeShowsTheNewProfile_CodeUnchanged()
    {
        var before = await MeAsync(_mert);

        Assert.Equal(HttpStatusCode.NoContent, (await Put(_mert, Body())).StatusCode);

        var me = await MeAsync(_mert);
        var profile = me.GetProperty("profile");
        Assert.Equal(("Mert Can", "Demir"), (me.GetProperty("firstName").GetString(), me.GetProperty("lastName").GetString()));
        Assert.Equal(("Goalkeeper", 5), (profile.GetProperty("preferredPosition").GetString(), profile.GetProperty("skillLevel").GetInt32()));
        Assert.Equal(before.GetProperty("profile").GetProperty("playerCode").GetString(), profile.GetProperty("playerCode").GetString());
    }

    [Fact]
    public async Task NewName_IsWhatOthersSeeOnTheRoster_AsShortName()
    {
        var (_, ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var matchId = await _scene.CreateMatchAsync(ahmet);
        await _scene.JoinAsync(matchId, ahmet, _mert);

        await Put(_mert, Body(first: "Emre", last: "Şahin"));

        using var roster = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", ahmet));
        var names = roster.RootElement.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("displayName").GetString()).ToList();
        Assert.Contains("Emre Ş.", names);
        Assert.DoesNotContain("Mert K.", names);
    }

    [Fact]
    public async Task PositionChange_MovesHimOnAnAutomaticLineup()
    {
        var (_, ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var matchId = await _scene.CreateMatchAsync(ahmet);
        await _scene.JoinAsync(matchId, ahmet, _mert);
        Assert.NotEqual("Goalkeeper", await LineOfAsync(matchId, ahmet, _mertId));

        await Put(_mert, Body(position: "Goalkeeper"));

        Assert.Equal("Goalkeeper", await LineOfAsync(matchId, ahmet, _mertId));
    }

    [Theory]
    [InlineData("{\"firstName\":\"\",\"lastName\":\"Kaya\",\"preferredPosition\":\"Forward\",\"skillLevel\":3,\"preferredDistrictId\":1}", "firstName")]
    [InlineData("{\"firstName\":\"Mert\",\"lastName\":\"Kaya\",\"preferredPosition\":\"Forward\",\"preferredDistrictId\":1}", "skillLevel")]
    public async Task BadBody_Is400_OnTheField_AndNothingChanges(string body, string field)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, "/api/me/profile") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _mert);
        using var problem = await MatchScenario.AssertProblemAsync(await _scene.Client.SendAsync(request), HttpStatusCode.BadRequest, "validation.failed");

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
        Assert.Equal("Mert", (await MeAsync(_mert)).GetProperty("firstName").GetString());
    }

    [Fact]
    public async Task LevelSix_Is400_FromTheDomain() =>
        await MatchScenario.AssertProblemAsync(await Put(_mert, Body(level: 6)), HttpStatusCode.BadRequest, "profile.invalid_skill_level");

    [Fact]
    public async Task UnknownDistrict_Is400() =>
        await MatchScenario.AssertProblemAsync(await Put(_mert, Body(district: 999_999)), HttpStatusCode.BadRequest, "profile.district_not_found");

    [Fact]
    public async Task UserWithoutProfile_Is403_AndTheNameDoesNotChange()
    {
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == _mertId).ExecuteDeleteAsync());

        await MatchScenario.AssertProblemAsync(await Put(_mert, Body()), HttpStatusCode.Forbidden, "profile.required");
        Assert.Equal("Mert", (await MeAsync(_mert)).GetProperty("firstName").GetString());
    }

    [Fact]
    public async Task Anonymous_Is401() =>
        await MatchScenario.AssertProblemAsync(await Put(null, Body()), HttpStatusCode.Unauthorized, "auth.unauthenticated");

    private Task<HttpResponseMessage> Put(string? token, object body) => _scene.SendAsync("PUT", "/api/me/profile", token, body);

    private async Task<JsonElement> MeAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", token));
        return json.RootElement.Clone();
    }

    // Kadro listesindeki sırası (playerId yalnızca organizatöre gider) → sahadaki yerin hattı.
    private async Task<string?> LineOfAsync(Guid matchId, string organizerToken, Guid playerId)
    {
        using var roster = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", organizerToken));
        var index = roster.RootElement.GetProperty("players").EnumerateArray().ToList()
            .FindIndex(p => p.GetProperty("playerId").GetGuid() == playerId);
        return roster.RootElement.GetProperty("lineup").GetProperty("teams").EnumerateArray()
            .SelectMany(team => team.GetProperty("slots").EnumerateArray())
            .Single(slot => slot.GetProperty("player").ValueKind == JsonValueKind.Number && slot.GetProperty("player").GetInt32() == index)
            .GetProperty("line").GetString();
    }
}
