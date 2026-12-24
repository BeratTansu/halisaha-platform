using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Venues;

/// <summary>
/// <c>/api/venues</c> uçtan uca: erişim politikası (Güvenlik ve KVKK dokümanı, endpoint tablosu), HTTP sözleşmesi,
/// gövdedeki yabancı alanların yok sayılması ve pasife alma. Admin, gerçek register + rol + login ile oluşur:
/// token'daki rol gerçek login'den gelir.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class VenueEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/venues";
    private const string Password = "halisaha1";

    private readonly HttpClient _client = fixture.Factory.CreateClient();
    private string _adminToken = null!;
    private string _playerToken = null!;

    public async Task InitializeAsync()
    {
        _playerToken = (await RegisterAsync()).Token;
        var (adminId, _, adminEmail) = await RegisterAsync();
        await fixture.MakeAdminAsync(adminId);
        _adminToken = await LoginAsync(adminEmail); // rol login'de token'a yazılır
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ---- erişim politikası ----

    public static TheoryData<string, string> AdminActions => new()
    {
        { "POST", Url },
        { "PUT", $"{Url}/1" },
        { "POST", $"{Url}/1/deactivate" },
        { "POST", $"{Url}/1/activate" },
    };

    [Theory]
    [MemberData(nameof(AdminActions))]
    public async Task AdminActions_Anonymous401_Player403(string method, string url)
    {
        var anonymous = await SendAsync(method, url, token: null, ValidBody());
        var player = await SendAsync(method, url, _playerToken, ValidBody());

        await AssertProblemAsync(anonymous, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await AssertProblemAsync(player, HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Theory]
    [InlineData(Url)]
    [InlineData($"{Url}/1")]
    public async Task Reads_Anonymous401(string url)
    {
        await AssertProblemAsync(await SendAsync("GET", url, token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    // ---- oluşturma ----

    [Fact]
    public async Task Create_Admin201_WithLocation_AndAPlayerCanReadIt()
    {
        var response = await SendAsync("POST", Url, _adminToken, ValidBody(name: "Arena Halısaha"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = await ReadJsonAsync(response);
        Assert.Equal(["id"], Names(created.RootElement));
        var id = created.RootElement.GetProperty("id").GetInt32();
        Assert.Equal($"/api/venues/{id}", response.Headers.Location?.AbsolutePath);

        var read = await SendAsync("GET", response.Headers.Location!.AbsolutePath, _playerToken);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var venue = await ReadJsonAsync(read);
        var root = venue.RootElement;
        Assert.Equal(["address", "district", "features", "id", "isActive", "latitude", "longitude", "name", "phone", "province"], Names(root));
        Assert.Equal("Arena Halısaha", root.GetProperty("name").GetString());
        Assert.True(root.GetProperty("isActive").GetBoolean());
        Assert.Equal(fixture.SeededDistrictId, root.GetProperty("district").GetProperty("id").GetInt32());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("province").GetProperty("name").GetString()));
    }

    [Fact]
    public async Task Create_ForeignFieldsInTheBody_AreIgnored()
    {
        // Mass assignment denemesi: istemci Id, aktiflik ve actor'ı kendisi belirlemeye çalışıyor.
        var body = new
        {
            id = 424242,
            isActive = false,
            actorId = Guid.NewGuid(),
            name = "Sızma Denemesi",
            address = "Moda Cd. 1",
            latitude = 40.98,
            longitude = 29.03,
            districtId = fixture.SeededDistrictId,
        };

        var response = await SendAsync("POST", Url, _adminToken, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = await ReadJsonAsync(response);
        var id = created.RootElement.GetProperty("id").GetInt32();
        Assert.NotEqual(424242, id);
        using var venue = await ReadJsonAsync(await SendAsync("GET", $"{Url}/{id}", _playerToken));
        Assert.True(venue.RootElement.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task Create_MissingLatitude_Is400_OnThatField()
    {
        var body = new { name = "Arena", address = "Moda Cd. 1", longitude = 29.03, districtId = fixture.SeededDistrictId };

        var response = await SendAsync("POST", Url, _adminToken, body);

        using var json = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal(["latitude"], Names(json.RootElement.GetProperty("errors")));
    }

    [Fact]
    public async Task Create_UnknownDistrict_Is400()
    {
        var response = await SendAsync("POST", Url, _adminToken, ValidBody(districtId: int.MaxValue));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "venue.district_not_found");
    }

    [Fact]
    public async Task Create_CoordinatesOutOfRange_Is400()
    {
        var response = await SendAsync("POST", Url, _adminToken, ValidBody(latitude: 200));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "venue.invalid_coordinates");
    }

    // ---- güncelleme ----

    [Fact]
    public async Task Update_Admin204_AndTheNewValuesAreRead()
    {
        var id = await CreateVenueAsync();

        var response = await SendAsync("PUT", $"{Url}/{id}", _adminToken, ValidBody(name: "Yeni Ad", address: "Yeni Adres"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var venue = await ReadJsonAsync(await SendAsync("GET", $"{Url}/{id}", _playerToken));
        Assert.Equal("Yeni Ad", venue.RootElement.GetProperty("name").GetString());
        Assert.Equal("Yeni Adres", venue.RootElement.GetProperty("address").GetString());
    }

    [Fact]
    public async Task Update_UnknownVenue_Is404()
    {
        await AssertProblemAsync(
            await SendAsync("PUT", $"{Url}/{int.MaxValue}", _adminToken, ValidBody()), HttpStatusCode.NotFound, "venue.not_found");
    }

    // ---- aktiflik ----

    [Fact]
    public async Task Deactivate_HidesTheVenueFromTheList_ButNotFromTheDetail_AndIsIdempotent()
    {
        var id = await CreateVenueAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("POST", $"{Url}/{id}/deactivate", _adminToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("POST", $"{Url}/{id}/deactivate", _adminToken)).StatusCode);

        Assert.DoesNotContain(id, await ListIdsAsync(fixture.SeededDistrictId));
        using var venue = await ReadJsonAsync(await SendAsync("GET", $"{Url}/{id}", _playerToken));
        Assert.False(venue.RootElement.GetProperty("isActive").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("POST", $"{Url}/{id}/activate", _adminToken)).StatusCode);
        Assert.Contains(id, await ListIdsAsync(fixture.SeededDistrictId));
    }

    [Fact]
    public async Task Deactivate_UnknownVenue_Is404()
    {
        await AssertProblemAsync(
            await SendAsync("POST", $"{Url}/{int.MaxValue}/deactivate", _adminToken), HttpStatusCode.NotFound, "venue.not_found");
    }

    // ---- okuma ----

    [Fact]
    public async Task List_FiltersByDistrict()
    {
        var id = await CreateVenueAsync();
        var otherDistrictId = await fixture.QueryAsync(context =>
            Task.FromResult(context.Districts.Where(d => d.Id != fixture.SeededDistrictId).OrderBy(d => d.Id).Select(d => d.Id).First()));

        Assert.Contains(id, await ListIdsAsync(fixture.SeededDistrictId));
        Assert.DoesNotContain(id, await ListIdsAsync(otherDistrictId));
    }

    [Fact]
    public async Task Get_UnknownVenue_Is404()
    {
        await AssertProblemAsync(await SendAsync("GET", $"{Url}/{int.MaxValue}", _playerToken), HttpStatusCode.NotFound, "venue.not_found");
    }

    // ---- yardımcılar ----

    private object ValidBody(string name = "Test Saha", string address = "Moda Cd. 1", double latitude = 40.98, int? districtId = null) =>
        new { name, address, latitude, longitude = 29.03, districtId = districtId ?? fixture.SeededDistrictId };

    private async Task<int> CreateVenueAsync()
    {
        var response = await SendAsync("POST", Url, _adminToken, ValidBody());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetInt32();
    }

    private async Task<List<int>> ListIdsAsync(int districtId)
    {
        var response = await SendAsync("GET", $"{Url}?districtId={districtId}", _playerToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return [.. json.RootElement.EnumerateArray().Select(v => v.GetProperty("id").GetInt32())];
    }

    private async Task<(Guid UserId, string Token, string Email)> RegisterAsync()
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = Password,
            firstName = "Ahmet",
            lastName = "Yılmaz",
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!, email);
    }

    private async Task<string> LoginAsync(string email)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private Task<HttpResponseMessage> SendAsync(string method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await ReadJsonAsync(response);
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        return json;
    }

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name).Order()];
}
