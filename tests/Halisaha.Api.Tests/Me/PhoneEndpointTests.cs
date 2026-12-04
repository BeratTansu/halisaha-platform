using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Me;

/// <summary><c>PUT /api/me/phone</c> uçtan uca (Dilim 14, G2): yalnızca kendin, 204 sonra <c>GET /api/me</c> yeni değeri gösterir.</summary>
[Collection(ApiCollection.Name)]
public sealed class PhoneEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private string _mert = null!;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Put_Is204_AndMeShowsTheTrimmedNumberAndTheSwitch()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await Put(_mert, new { phoneNumber = " 0541 200 30 40 ", showOnRoster = true })).StatusCode);

        var me = await MeAsync(_mert);
        Assert.Equal(("0541 200 30 40", true), (me.GetProperty("phoneNumber").GetString(), me.GetProperty("showPhoneOnRoster").GetBoolean()));
    }

    [Fact]
    public async Task EmptyNumber_DeletesIt()
    {
        await Put(_mert, new { phoneNumber = "0541 200 30 40", showOnRoster = true });

        Assert.Equal(HttpStatusCode.NoContent, (await Put(_mert, new { phoneNumber = "", showOnRoster = false })).StatusCode);

        var me = await MeAsync(_mert);
        Assert.Equal((JsonValueKind.Null, false), (me.GetProperty("phoneNumber").ValueKind, me.GetProperty("showPhoneOnRoster").GetBoolean()));
    }

    [Theory]
    [InlineData("{\"phoneNumber\":null,\"showOnRoster\":true}", "showOnRoster")]
    [InlineData("{\"phoneNumber\":\"0541 200 30 40\"}", "showOnRoster")]
    [InlineData("{\"phoneNumber\":\"0541-200\",\"showOnRoster\":false}", "phoneNumber")]
    public async Task BadBody_Is400_OnTheField_AndNothingChanges(string body, string field)
    {
        await Put(_mert, new { phoneNumber = "0532 000 00 00", showOnRoster = true });

        var request = new HttpRequestMessage(HttpMethod.Put, "/api/me/phone") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _mert);
        using var problem = await MatchScenario.AssertProblemAsync(await _scene.Client.SendAsync(request), HttpStatusCode.BadRequest, "validation.failed");

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
        Assert.Equal("0532 000 00 00", (await MeAsync(_mert)).GetProperty("phoneNumber").GetString());
    }

    [Fact]
    public async Task Anonymous_Is401() =>
        await MatchScenario.AssertProblemAsync(await Put(null, new { phoneNumber = (string?)null, showOnRoster = false }),
            HttpStatusCode.Unauthorized, "auth.unauthenticated");

    private Task<HttpResponseMessage> Put(string? token, object body) => _scene.SendAsync("PUT", "/api/me/phone", token, body);

    private async Task<JsonElement> MeAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", token));
        return json.RootElement.Clone();
    }
}
