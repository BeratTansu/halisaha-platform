using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// <c>POST /api/auth/refresh</c> uçtan uca (Dilim 11): çerezle yenileme, yeni çerez, aynı oturum bitişi, tekrar
/// kullanımda bütün oturumun düşmesi, güncel roller, reddedilen çerezin silinmesi ve ayrı IP kotası. Kuralların
/// ayrıntısı Infrastructure, akışın sırası Application testlerinde.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class RefreshEndpointTests(ApiFixture fixture)
{
    private const string RefreshUrl = "/api/auth/refresh";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task ValidCookie_Returns200_LikeLogin_WithANewCookie_EndingWhenTheSessionEnds()
    {
        var (_, userId, registered) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var first = SessionCookies.RefreshCookie(registered);

        var response = await RefreshAsync(_client, first.Value.Value);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(["accessToken", "expiresIn", "userId"], json.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(userId, json.RootElement.GetProperty("userId").GetGuid());
        Assert.Equal(15 * 60, json.RootElement.GetProperty("expiresIn").GetInt32()); // login'le aynı süre
        Assert.True(response.Headers.CacheControl?.NoStore);

        var second = SessionCookies.RefreshCookie(response);
        Assert.NotEqual(first.Value.Value, second.Value.Value);
        Assert.True(second.HttpOnly);
        Assert.Equal("/api/auth", second.Path.Value);
        Assert.Equal(first.Expires, second.Expires); // mutlak ömür: yenileme oturumu uzatmaz
    }

    [Fact]
    public async Task TheNewAccessToken_IsAcceptedByTheApp()
    {
        var (_, userId, registered) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var response = await RefreshAsync(_client, SessionCookies.RefreshCookie(registered).Value.Value);

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var me = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("accessToken").GetString());
        var meResponse = await _client.SendAsync(me);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        using var meJson = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync());
        Assert.Equal(userId, meJson.RootElement.GetProperty("userId").GetGuid());
    }

    [Fact]
    public async Task NoCookie_Is401RefreshInvalid()
    {
        var response = await RefreshAsync(_client, cookie: null);

        await AssertRefreshInvalidAsync(response);
    }

    [Fact]
    public async Task UnknownCookie_Is401_AndTheBrowserIsToldToDeleteIt()
    {
        var response = await RefreshAsync(_client, "bilinmeyen-deger");

        await AssertRefreshInvalidAsync(response);
        var deleted = SessionCookies.RefreshCookie(response);
        Assert.True(deleted.Expires < DateTimeOffset.UtcNow, "an expiry in the past tells the browser to drop the cookie");
        Assert.Equal("/api/auth", deleted.Path.Value); // aynı yol, yoksa tarayıcı başka bir çerez sayar
        Assert.True(deleted.Secure);
    }

    [Fact]
    public async Task ReusedCookie_Is401_AndTheWholeSessionEnds_EvenTheNewestCookie()
    {
        // Ahmet yeniledi (eski -> yeni). Eski çerezin kopyasıyla gelen (hırsız) reddedilir ve Ahmet'in yeni çerezi
        // de artık çalışmaz: kimin hırsız olduğu bilinemez, ikisi de giriş yapmalı.
        var (_, _, registered) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var old = SessionCookies.RefreshCookie(registered).Value.Value!;
        var newest = SessionCookies.RefreshCookie(await RefreshAsync(_client, old)).Value.Value!;

        await AssertRefreshInvalidAsync(await RefreshAsync(_client, old));
        await AssertRefreshInvalidAsync(await RefreshAsync(_client, newest));
    }

    [Fact]
    public async Task RolesAreReadAgain_AnAdminPromotedAfterLogin_GetsAnAdminToken()
    {
        await using var factory = fixture.CreateFactory(AuthTestController.AddTo);
        using var client = factory.CreateClient();
        var (_, userId, registered) = await SessionCookies.RegisterAsync(client, fixture.SeededDistrictId);
        await fixture.MakeAdminAsync(userId);

        var refreshed = await RefreshAsync(client, SessionCookies.RefreshCookie(registered).Value.Value);

        using var json = JsonDocument.Parse(await refreshed.Content.ReadAsStringAsync());
        var admin = new HttpRequestMessage(HttpMethod.Get, $"/{AuthTestController.BasePath}/admin");
        admin.Headers.Authorization = new AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(admin)).StatusCode);
    }

    [Fact]
    public async Task TheThirdRefreshInAMinute_Is429_AndLoginStillWorks()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:Refresh:PermitLimit", "2"));
        using var client = factory.CreateClient();
        var (email, _, _) = await SessionCookies.RegisterAsync(client, fixture.SeededDistrictId);

        await RefreshAsync(client, "a");
        await RefreshAsync(client, "b");
        var third = await RefreshAsync(client, "c");

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        using var json = JsonDocument.Parse(await third.Content.ReadAsStringAsync());
        Assert.Equal("system.rate_limited", json.RootElement.GetProperty("code").GetString());
        Assert.True(third.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(client, email)).StatusCode); // ayrı kota
    }

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, RefreshUrl);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie}");
        }

        return client.SendAsync(request);
    }

    private static async Task AssertRefreshInvalidAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.refresh_invalid", json.RootElement.GetProperty("code").GetString());
        Assert.True(json.RootElement.TryGetProperty("traceId", out _));
    }
}
