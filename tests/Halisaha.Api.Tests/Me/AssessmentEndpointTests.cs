using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// <c>GET/PUT /api/me/assessment</c> uçtan uca (Dilim 22, N22-5/6): cevaplar → seviye sunucuda; <c>GET /api/me</c> ve
/// sonuç ekranı aynı hesabı gösterir; yalnızca kendisi.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AssessmentEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/me/assessment";
    private MatchScenario _scene = null!;
    private Guid _mertId;
    private string _mert = null!;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    // Sonuç ekranındaki forvet: hız 4, şut 5, pas 3, teknik 4, defans 2 → 4,2 → 4.
    private static Dictionary<string, int> Answers() => new()
    {
        ["Pace"] = 3, ["Shooting"] = 4, ["Passing"] = 2, ["Technique"] = 3, ["Defending"] = 1, ["Frequency"] = 3, ["TeamHistory"] = 1,
    };

    private static object Body(string position = "Forward", string side = "Right", string? secondary = "Midfielder", object? answers = null) =>
        new { preferredPosition = position, side, secondaryPosition = secondary, answers = answers ?? Answers() };

    private Task<HttpResponseMessage> Put(string token, object body) => _scene.SendAsync("PUT", Url, token, body);

    private async Task<JsonElement> MeProfileAsync()
    {
        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", _mert));
        return me.RootElement.GetProperty("profile").Clone();
    }

    [Fact]
    public async Task NewPlayer_IsPending_WithTheProvisionalLevel()
    {
        var response = await _scene.SendAsync("GET", Url, _mert);

        using var json = await MatchScenario.ReadJsonAsync(response);
        var root = json.RootElement;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["answers", "assessedAt", "attributes", "calculation", "isPending", "preferredPosition", "secondaryPosition", "side", "skillLevel"],
            root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.True(root.GetProperty("isPending").GetBoolean());
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null), (root.GetProperty("calculation").ValueKind, root.GetProperty("assessedAt").ValueKind));
        Assert.Equal(3, root.GetProperty("skillLevel").GetInt32());
        Assert.Empty(root.GetProperty("answers").EnumerateObject());
    }

    [Fact]
    public async Task Put_ComputesTheLevel_AndMeShowsIt()
    {
        var response = await Put(_mert, Body());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        var root = json.RootElement;
        Assert.False(root.GetProperty("isPending").GetBoolean());
        Assert.Equal(4, root.GetProperty("skillLevel").GetInt32());
        Assert.Equal(4.2m, root.GetProperty("calculation").GetProperty("weightedAverage").GetDecimal());
        Assert.Equal(("Right", "Midfielder"), (root.GetProperty("side").GetString(), root.GetProperty("secondaryPosition").GetString()));
        Assert.Equal(4, root.GetProperty("answers").GetProperty("Shooting").GetInt32());
        var shooting = root.GetProperty("attributes").EnumerateArray().Single(a => a.GetProperty("attribute").GetString() == "Shooting");
        Assert.Equal((5, 0.40m), (shooting.GetProperty("value").GetInt32(), shooting.GetProperty("weight").GetDecimal()));

        var profile = await MeProfileAsync();
        Assert.Equal(4, profile.GetProperty("skillLevel").GetInt32());
        Assert.False(profile.GetProperty("assessmentPending").GetBoolean());
        Assert.Equal([4, 5, 3, 4, 2], profile.GetProperty("attributes").EnumerateArray().Select(a => a.GetProperty("value").GetInt32()));

        // Arama, öneri ve dengeleme seviyeyi kolondan okur: kolon da 4.
        Assert.Equal(4, await fixture.QueryAsync(context =>
            context.PlayerProfiles.Where(p => p.UserId == _mertId).Select(p => p.SkillLevel).SingleAsync()));
    }

    [Fact]
    public async Task Goalkeeper_AnswersGoalkeeping_AndHasNoSide()
    {
        var answers = Answers();
        answers["Goalkeeping"] = 4;

        using var json = await MatchScenario.ReadJsonAsync(await Put(_mert, Body("Goalkeeper", "Left", null, answers)));

        // Pas 3 · .20 + kalecilik 5 · .80 = 4,6 → 5.
        Assert.Equal((5, "Any"), (json.RootElement.GetProperty("skillLevel").GetInt32(), json.RootElement.GetProperty("side").GetString()));
    }

    [Fact]
    public async Task AnsweringAgain_Recomputes()
    {
        await Put(_mert, Body());
        var answers = Answers();
        answers["Shooting"] = 1; // şut 2: 1 + 0,8 + 0,3 + 0,8 + 0,1 = 3,0

        using var json = await MatchScenario.ReadJsonAsync(await Put(_mert, Body(answers: answers)));

        Assert.Equal(3, json.RootElement.GetProperty("skillLevel").GetInt32());
        Assert.Equal(3, (await MeProfileAsync()).GetProperty("skillLevel").GetInt32());
    }

    [Theory]
    [InlineData("missing", "assessment.missing_answer")]
    [InlineData("goalkeeping", "assessment.unexpected_answer")]
    [InlineData("range", "assessment.invalid_answer")]
    [InlineData("same-line", "profile.invalid_secondary_position")]
    public async Task DomainRule_Is400_AndTheLevelStays(string mistake, string code)
    {
        var answers = Answers();
        var secondary = "Midfielder";
        switch (mistake)
        {
            case "missing": answers.Remove("Defending"); break;
            case "goalkeeping": answers["Goalkeeping"] = 2; break;
            case "range": answers["TeamHistory"] = 4; break;
            default: secondary = "Forward"; break;
        }

        await MatchScenario.AssertProblemAsync(await Put(_mert, Body(secondary: secondary, answers: answers)), HttpStatusCode.BadRequest, code);

        Assert.True((await MeProfileAsync()).GetProperty("assessmentPending").GetBoolean());
    }

    [Theory]
    [InlineData("""{"preferredPosition":"Forward","side":"Right","answers":{"Speed":3}}""", "answers.Speed")]
    [InlineData("""{"preferredPosition":"Forward","answers":{}}""", "side")]
    [InlineData("""{"preferredPosition":"Forward","side":"Right"}""", "answers")]
    public async Task BadBody_Is400_ValidationFailed(string body, string field)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, Url) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _mert);

        using var problem = await MatchScenario.AssertProblemAsync(await _scene.Client.SendAsync(request), HttpStatusCode.BadRequest, "validation.failed");

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _),
            problem.RootElement.GetProperty("errors").GetRawText());
    }

    [Fact]
    public async Task UserWithoutProfile_Is403_BothWays()
    {
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == _mertId).ExecuteDeleteAsync());

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", Url, _mert), HttpStatusCode.Forbidden, "profile.required");
        await MatchScenario.AssertProblemAsync(await Put(_mert, Body()), HttpStatusCode.Forbidden, "profile.required");
    }

    [Fact]
    public async Task Anonymous_Is401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.SendAsync("GET", Url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Put(null!, Body())).StatusCode);
    }
}
