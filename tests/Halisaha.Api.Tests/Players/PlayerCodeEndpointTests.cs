using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Players;

/// <summary>
/// Oyuncu kodu uçtan uca (Dilim 10): /api/me kendi kodunu "HS-XXXX-XXXX" gösterir, kodla tek kişi bulunur, yazım
/// toleranslı, liste yok; kod araması IP başına sınırlı ve girişin kotasından ayrı.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PlayerCodeEndpointTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task MertsCodeFromHisProfile_FindsExactlyMert_HoweverItIsTyped()
    {
        var (mertId, mertToken) = await RegisterAsync(_client, "Mert", "Kaya");
        var (_, ahmetToken) = await RegisterAsync(_client, "Ahmet", "Yılmaz");
        var shown = await MyCodeAsync(_client, mertToken);

        foreach (var typed in new[] { shown, shown.ToLowerInvariant(), shown.Replace("HS-", "#", StringComparison.Ordinal).Replace("-", " ", StringComparison.Ordinal) })
        {
            var response = await GetAsync(_client, $"/api/players/by-code/{Uri.EscapeDataString(typed)}", ahmetToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(["displayName", "playerId", "position"], json.RootElement.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal((mertId, "Mert K."), (json.RootElement.GetProperty("playerId").GetGuid(), json.RootElement.GetProperty("displayName").GetString()));
        }
    }

    [Fact]
    public async Task BadCode400_UnknownCode404_Anonymous401()
    {
        var (_, token) = await RegisterAsync(_client, "Ahmet", "Yılmaz");

        await AssertProblemAsync(await GetAsync(_client, "/api/players/by-code/mert", token), HttpStatusCode.BadRequest, "player.invalid_code");
        await AssertProblemAsync(await GetAsync(_client, "/api/players/by-code/HS-2222-2222", token), HttpStatusCode.NotFound, "player.not_found");
        await AssertProblemAsync(await GetAsync(_client, "/api/players/by-code/HS-2222-2222", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task TheThirdLookupInAMinute_Is429_WithRetryAfter_AndLoginStillWorks()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:PlayerCode:PermitLimit", "2"));
        using var client = factory.CreateClient();
        var (_, token) = await RegisterAsync(client, "Ahmet", "Yılmaz");

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, "/api/players/by-code/HS-2222-2222", token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(client, "/api/players/by-code/HS-2222-2223", token)).StatusCode);
        var third = await GetAsync(client, "/api/players/by-code/HS-2222-2224", token);

        await AssertProblemAsync(third, HttpStatusCode.TooManyRequests, "system.rate_limited");
        Assert.True(third.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(client, "/api/me", token)).StatusCode); // ayrı kota: diğer istekler etkilenmez
    }

    private async Task<(Guid UserId, string Token)> RegisterAsync(HttpClient client, string firstName, string lastName)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName,
            lastName,
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private static async Task<string> MyCodeAsync(HttpClient client, string token)
    {
        var response = await GetAsync(client, "/api/me", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("profile").GetProperty("playerCode").GetString()!;
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, string url, string? token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client.SendAsync(request);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
    }
}
