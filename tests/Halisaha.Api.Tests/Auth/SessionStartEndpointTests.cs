using System.Net;
using System.Net.Http.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.Net.Http.Headers;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// Login ve register oturum başlatır (Dilim 11): refresh token gövdede değil çerezde, çerezin her özniteliği bir
/// kararın karşılığı (<see cref="RefreshTokenCookie"/>). Gövde sözleşmesi (L7) değişmez; onu LoginEndpointTests ve
/// RegisterEndpointTests kontrol eder.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SessionStartEndpointTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    [Fact]
    public async Task Login_SetsTheRefreshCookie_HttpOnlySecureStrict_OnlyForAuthEndpoints_UntilTheSessionEnds()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var before = DateTimeOffset.UtcNow;

        var response = await SessionCookies.LoginAsync(_client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = SessionCookies.RefreshCookie(response);
        Assert.True(cookie.HttpOnly, "page code must not read the refresh token");
        Assert.True(cookie.Secure, "the refresh token travels only over HTTPS");
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Strict, cookie.SameSite);
        Assert.Equal("/api/auth", cookie.Path.Value);
        Assert.Null(cookie.Domain.Value); // yalnızca API'nin kendi adı
        // Oturum 30 gün (appsettings, karar 2A); çerez de o an biter. Saniyeye yuvarlanır.
        Assert.InRange(cookie.Expires!.Value, before.AddDays(30).AddSeconds(-2), DateTimeOffset.UtcNow.AddDays(30).AddSeconds(2));
    }

    [Fact]
    public async Task Login_TheCookieValueIsStoredOnlyAsAHash_AndIsNotInTheBody()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var response = await SessionCookies.LoginAsync(_client, email);

        var value = SessionCookies.RefreshCookie(response).Value.Value!;
        Assert.Equal(43, value.Length);
        Assert.Equal(1, await SessionCookies.CountStoredAsync(fixture, value));
        Assert.DoesNotContain(value, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Register_StartsASessionToo()
    {
        var (_, userId, response) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var value = SessionCookies.RefreshCookie(response).Value.Value!;
        Assert.Equal(1, await SessionCookies.CountStoredAsync(fixture, value));
        Assert.Equal(1, await SessionCookies.CountSessionsAsync(fixture, userId));
    }

    [Fact]
    public async Task EveryLogin_StartsItsOwnSession()
    {
        // Ahmet telefondan ve bilgisayardan giriş yapıyor: iki ayrı oturum, biri diğerini düşürmez.
        var (email, userId, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var phone = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_client, email)).Value.Value!;
        var laptop = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_client, email)).Value.Value!;

        Assert.NotEqual(phone, laptop);
        Assert.Equal(3, await SessionCookies.CountSessionsAsync(fixture, userId)); // kayıt + iki giriş
    }

    [Fact]
    public async Task FailedLogin_SetsNoCookie_AndStartsNoSession()
    {
        var (email, userId, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var response = await SessionCookies.LoginAsync(_client, email, "yanlis-parola1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains(HeaderNames.SetCookie));
        Assert.Equal(1, await SessionCookies.CountSessionsAsync(fixture, userId)); // yalnızca kayıttaki
    }

    [Fact]
    public async Task RejectedRegistration_SetsNoCookie()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = SessionCookies.Password,
            firstName = "Mert",
            lastName = "Kaya",
            preferredPosition = "Defender",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(response.Headers.Contains(HeaderNames.SetCookie));
    }
}
