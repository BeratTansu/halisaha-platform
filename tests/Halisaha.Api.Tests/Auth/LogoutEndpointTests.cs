using System.Net;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// <c>POST /api/auth/logout</c> uçtan uca (Dilim 11): bu cihazın oturumu biter ve çerezi silinir; diğer cihaz sürer;
/// çerezsiz ya da bilinmeyen çerezle de 204. Anonim: access token gönderilmez.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LogoutEndpointTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Logout_Returns204_DeletesTheCookie_AndTheSessionNoLongerRefreshes()
    {
        var (_, _, registered) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var cookie = SessionCookies.RefreshCookie(registered).Value.Value!;

        var response = await PostAsync("/api/auth/logout", cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var deleted = SessionCookies.RefreshCookie(response);
        Assert.True(deleted.Expires < DateTimeOffset.UtcNow);
        Assert.Equal("/api/auth", deleted.Path.Value);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync("/api/auth/refresh", cookie)).StatusCode);
    }

    [Fact]
    public async Task Logout_OnThePhone_KeepsTheLaptopSignedIn()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var phone = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_client, email)).Value.Value!;
        var laptop = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_client, email)).Value.Value!;

        await PostAsync("/api/auth/logout", phone);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync("/api/auth/refresh", laptop)).StatusCode);
    }

    [Fact]
    public async Task LogoutWithAnOlderCookieOfTheSession_EndsTheWholeSession()
    {
        // Sekmelerden biri eski çerezle çıkış istiyor: hangi çerez gelirse gelsin, oturumun kendisi biter.
        var (_, _, registered) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var old = SessionCookies.RefreshCookie(registered).Value.Value!;
        var newest = SessionCookies.RefreshCookie(await PostAsync("/api/auth/refresh", old)).Value.Value!;

        await PostAsync("/api/auth/logout", old);

        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync("/api/auth/refresh", newest)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("bilinmeyen-deger")]
    public async Task Logout_WithoutAValidCookie_IsStill204(string? cookie)
    {
        var response = await PostAsync("/api/auth/logout", cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(SessionCookies.FindRefreshCookie(response)); // tarayıcıda ne kaldıysa silinsin
    }

    [Fact]
    public async Task Logout_SharesTheRefreshQuota()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:Refresh:PermitLimit", "2"));
        using var client = factory.CreateClient();

        await client.PostAsync("/api/auth/refresh", content: null);
        await client.PostAsync("/api/auth/logout", content: null);
        var third = await client.PostAsync("/api/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    private Task<HttpResponseMessage> PostAsync(string url, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie}");
        }

        return _client.SendAsync(request);
    }
}
