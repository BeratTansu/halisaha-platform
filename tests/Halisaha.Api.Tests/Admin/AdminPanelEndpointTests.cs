using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Admin;

/// <summary>
/// Dilim 36a uçtan uca: panelin uçları yalnızca Admin'e; Özet'te kişi bilgisi yok; yönetici kapattığı sahayı tabloda görmeye devam eder.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminPanelEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Theory]
    [InlineData("/api/admin/overview")]
    [InlineData("/api/admin/reports/open-count")]
    [InlineData("/api/admin/venues")]
    [InlineData("/api/admin/venues/1")]
    public async Task Panel_IsForAdminsOnly(string url)
    {
        var (_, player) = await _scene.RegisterAsync("Mert", "Kaya");

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", url, null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", url, player), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task Overview_HasTotalsAndEightWeeks_ButNoPerson()
    {
        var admin = await AdminTokenAsync();
        var (organizerId, organizer) = await _scene.RegisterAsync("Zebercet", "Panelsiz");
        await _scene.CreateMatchAsync(organizer);

        var response = await _scene.SendAsync("GET", "/api/admin/overview", admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(text);
        Assert.Equal(["attention", "busyVenues", "districtsWithoutVenue", "matches", "members", "venues", "weeks"],
            json.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(8, json.RootElement.GetProperty("weeks").GetArrayLength());
        Assert.True(json.RootElement.GetProperty("matches").GetProperty("upcoming").GetInt32() > 0);
        Assert.DoesNotContain("Zebercet", text, StringComparison.Ordinal);
        Assert.DoesNotContain(organizerId.ToString(), text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ClosedVenue_StaysInTheAdminTable_AndLeavesThePlayersList()
    {
        var admin = await AdminTokenAsync();
        var name = $"Panel {Guid.NewGuid():N}";
        var created = await _scene.SendAsync("POST", "/api/venues", admin, Body(name, 40.98, 29.03));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/venues/{id}/deactivate", admin)).StatusCode);

        using var closed = await MatchScenario.ReadJsonAsync(
            await _scene.SendAsync("GET", $"/api/admin/venues?search={name.ToUpperInvariant()}&status=Closed&sort=UpcomingMatches", admin));
        Assert.Equal((1, 0, 1), (closed.RootElement.GetProperty("total").GetInt32(),
            closed.RootElement.GetProperty("activeCount").GetInt32(), closed.RootElement.GetProperty("closedCount").GetInt32()));
        var row = closed.RootElement.GetProperty("items")[0];
        Assert.Equal((id, false, 0), (row.GetProperty("id").GetInt32(), row.GetProperty("isActive").GetBoolean(), row.GetProperty("upcomingMatches").GetInt32()));

        using var single = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/admin/venues/{id}", admin));
        Assert.Equal(name, single.RootElement.GetProperty("name").GetString());
        Assert.DoesNotContain(name, await (await _scene.SendAsync("GET", "/api/venues", admin)).Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    [InlineData("status=Silindi")]
    public async Task Venues_BadQuery_Is400(string query)
    {
        var response = await _scene.SendAsync("GET", $"/api/admin/venues?{query}", await AdminTokenAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SwappedCoordinates_Are400_OnCreateAndUpdate_AndChangeNothing()
    {
        var admin = await AdminTokenAsync();
        var name = $"Ters {Guid.NewGuid():N}";
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", "/api/venues", admin, Body(name, 29.03, 40.98)), HttpStatusCode.BadRequest, "venue.outside_turkey");

        var created = await _scene.SendAsync("POST", "/api/venues", admin, Body(name, 40.98, 29.03));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("PUT", $"/api/venues/{id}", admin, Body("Yeni", 29.03, 40.98)), HttpStatusCode.BadRequest, "venue.outside_turkey");

        using var venue = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/admin/venues/{id}", admin));
        Assert.Equal(name, venue.RootElement.GetProperty("name").GetString());
    }

    private object Body(string name, double latitude, double longitude) =>
        new { name, address = "Moda Cd. 1", latitude, longitude, districtId = fixture.SeededDistrictId };

    private async Task<string> AdminTokenAsync()
    {
        var (email, userId, _) = await SessionCookies.RegisterAsync(_scene.Client, fixture.SeededDistrictId);
        await fixture.MakeAdminAsync(userId);
        var login = await SessionCookies.LoginAsync(_scene.Client, email);
        return (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }
}
