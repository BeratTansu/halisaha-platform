using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Availability;

/// <summary><c>/api/me/availability</c> uçtan uca (Dilim 27): kur, oku, yerine yaz, uzat, kapat; doğrulama ve erişim.</summary>
[Collection(ApiCollection.Name)]
public sealed class AvailabilityEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/me/availability";
    private MatchScenario _scene = null!;
    private (int Home, int Neighbour, int Foreign) _districts;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _districts = await _scene.DistrictsAsync(provinceIndex: 30);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Anonymous_Is401_OnEveryEndpoint()
    {
        foreach (var (method, url) in new[] { ("GET", Url), ("PUT", Url), ("POST", Url + "/extend"), ("DELETE", Url) })
        {
            await MatchScenario.AssertProblemAsync(await _scene.SendAsync(method, url, null, method == "PUT" ? new { } : null),
                HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }
    }

    [Fact]
    public async Task Get_Is204_WhenNotAvailable()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home, "Goalkeeper");

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", Url, ahmet.Token)).StatusCode);
    }

    [Fact]
    public async Task Put_ThenGet_ShowsTheChoice_AndAPutReplacesIt()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home, "Goalkeeper");

        await _scene.SetAvailableAsync(ahmet.Token, [3, 1], ["Evening", "Night"], ["Goalkeeper"], [_districts.Home, _districts.Neighbour]);

        var first = await GetAsync(ahmet.Token);
        Assert.Equal([_scene.Today().AddDays(1), _scene.Today().AddDays(3)], Dates(first));
        Assert.Equal(["Evening", "Night"], Strings(first, "slots"));
        Assert.Equal(["Goalkeeper"], Strings(first, "positions"));
        Assert.Equal([_districts.Home, _districts.Neighbour], first.GetProperty("districts").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()));
        Assert.False(string.IsNullOrEmpty(first.GetProperty("districts")[0].GetProperty("name").GetString()));
        Assert.Equal(("Everyone", false), (first.GetProperty("visibility").GetString(), first.GetProperty("repeats").GetBoolean()));
        Assert.Equal(["days", "districts", "expiresAt", "positions", "repeats", "slots", "visibility"],
            first.EnumerateObject().Select(p => p.Name).Order());

        await _scene.SetAvailableAsync(ahmet.Token, [2], ["Any"], ["Any"], [_districts.Neighbour], "KnownOnly", repeats: true);

        var second = await GetAsync(ahmet.Token);
        Assert.Equal(["Any"], Strings(second, "slots"));
        Assert.Equal(["Any"], Strings(second, "positions"));
        Assert.Equal(("KnownOnly", true), (second.GetProperty("visibility").GetString(), second.GetProperty("repeats").GetBoolean()));
        Assert.Equal(_scene.Clock.GetUtcNow().AddDays(28), second.GetProperty("expiresAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task OneOff_DisappearsAfterItsLastDay()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Day"], ["Forward"], [_districts.Home]);

        _scene.Clock.Advance(TimeSpan.FromDays(3));

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", Url, ahmet.Token)).StatusCode);
    }

    public static TheoryData<string, string> BadBodies => new()
    {
        { "{\"days\":[],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[HOME],\"visibility\":\"Everyone\",\"repeats\":false}", "days" },
        { "{\"days\":[\"PAST\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[HOME],\"visibility\":\"Everyone\",\"repeats\":false}", "days" },
        { "{\"days\":[\"FAR\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[HOME],\"visibility\":\"Everyone\",\"repeats\":false}", "days" },
        { "{\"days\":[\"TODAY\"],\"slots\":[],\"positions\":[\"Any\"],\"districtIds\":[HOME],\"visibility\":\"Everyone\",\"repeats\":false}", "slots" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[],\"districtIds\":[HOME],\"visibility\":\"Everyone\",\"repeats\":false}", "positions" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[],\"visibility\":\"Everyone\",\"repeats\":false}", "districtIds" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[HOME,NEIGHBOUR,1,2],\"visibility\":\"Everyone\",\"repeats\":false}", "districtIds" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[FOREIGN],\"visibility\":\"Everyone\",\"repeats\":false}", "districtIds" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[999999],\"visibility\":\"Everyone\",\"repeats\":false}", "districtIds" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[HOME],\"repeats\":false}", "visibility" },
        { "{\"days\":[\"TODAY\"],\"slots\":[\"Day\"],\"positions\":[\"Any\"],\"districtIds\":[HOME],\"visibility\":\"Everyone\"}", "repeats" },
    };

    [Theory]
    [MemberData(nameof(BadBodies))]
    public async Task BadBody_Is400_OnTheField_AndNothingIsStored(string template, string field)
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        var today = _scene.Today();
        var body = template
            .Replace("TODAY", today.ToString("yyyy-MM-dd"), StringComparison.Ordinal)
            .Replace("PAST", today.AddDays(-1).ToString("yyyy-MM-dd"), StringComparison.Ordinal)
            .Replace("FAR", today.AddDays(7).ToString("yyyy-MM-dd"), StringComparison.Ordinal)
            .Replace("NEIGHBOUR", _districts.Neighbour.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("FOREIGN", _districts.Foreign.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("HOME", _districts.Home.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);

        var request = new HttpRequestMessage(HttpMethod.Put, Url) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ahmet.Token);
        using var problem = await MatchScenario.AssertProblemAsync(await _scene.Client.SendAsync(request), HttpStatusCode.BadRequest, "validation.failed");

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _), problem.RootElement.ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", Url, ahmet.Token)).StatusCode);
    }

    [Fact]
    public async Task AnAdminWithoutAProfile_Is409()
    {
        var admin = await _scene.RegisterInAsync("Admin", _districts.Home);
        await _scene.QueryAsync(async context =>
        {
            context.PlayerProfiles.Remove(await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(
                context.PlayerProfiles, p => p.UserId == admin.UserId));
            return await context.SaveChangesAsync();
        });

        await MatchScenario.AssertProblemAsync(
            await _scene.PutAvailabilityAsync(admin.Token, [1], ["Day"], ["Any"], [_districts.Home]),
            HttpStatusCode.Conflict, "availability.profile_required");
    }

    [Fact]
    public async Task ASuspendedPlayerWithAStillValidToken_Is409()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        await _scene.QueryAsync(context => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteUpdateAsync(
            context.PlayerProfiles.Where(p => p.UserId == ahmet.UserId), s => s.SetProperty(p => p.SuspendedAt, _scene.Clock.GetUtcNow())));

        await MatchScenario.AssertProblemAsync(
            await _scene.PutAvailabilityAsync(ahmet.Token, [1], ["Day"], ["Any"], [_districts.Home]),
            HttpStatusCode.Conflict, "availability.profile_required");
    }

    [Fact]
    public async Task Extend_IsNotFound_AfterAWeeklyOneEnded()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Day"], ["Any"], [_districts.Home], repeats: true);

        _scene.Clock.Advance(TimeSpan.FromDays(28));

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url + "/extend", ahmet.Token), HttpStatusCode.NotFound, "availability.not_found");
    }

    [Fact]
    public async Task Extend_RestartsFourWeeks_ForAWeeklyOne_AndIsRefusedOtherwise()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url + "/extend", ahmet.Token), HttpStatusCode.NotFound, "availability.not_found");

        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Day"], ["Any"], [_districts.Home]);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", Url + "/extend", ahmet.Token), HttpStatusCode.Conflict, "availability.not_repeating");

        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Day"], ["Any"], [_districts.Home], repeats: true);
        _scene.Clock.Advance(TimeSpan.FromDays(10));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", Url + "/extend", ahmet.Token)).StatusCode);

        Assert.Equal(_scene.Clock.GetUtcNow().AddDays(28), (await GetAsync(ahmet.Token)).GetProperty("expiresAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Delete_ClearsIt_AndIsIdempotent()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Day"], ["Any"], [_districts.Home]);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", Url, ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", Url, ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("GET", Url, ahmet.Token)).StatusCode);
    }

    [Fact]
    public async Task OnlyHisOwnRowIsTouched()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _districts.Home);
        var mert = await _scene.RegisterInAsync("Mert", _districts.Home);
        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Day"], ["Any"], [_districts.Home]);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", Url, mert.Token)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _scene.SendAsync("GET", Url, ahmet.Token)).StatusCode);
    }

    [Fact]
    public async Task TheEndpoints_HaveTheirOwnQuota_OutsideTheAuthLimit()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:Availability:PermitLimit", "2"));
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(Url)).StatusCode);
        await MatchScenario.AssertProblemAsync(await client.GetAsync(Url), HttpStatusCode.TooManyRequests, "system.rate_limited");
    }

    private async Task<JsonElement> GetAsync(string token)
    {
        var response = await _scene.SendAsync("GET", Url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.Clone();
    }

    private static List<DateOnly> Dates(JsonElement json) =>
        [.. json.GetProperty("days").EnumerateArray().Select(d => DateOnly.Parse(d.GetString()!, System.Globalization.CultureInfo.InvariantCulture))];

    private static List<string> Strings(JsonElement json, string name) =>
        [.. json.GetProperty(name).EnumerateArray().Select(e => e.GetString()!)];
}
