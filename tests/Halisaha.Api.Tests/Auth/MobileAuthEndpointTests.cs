using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;

namespace Halisaha.Api.Tests.Auth;

/// <summary>Telefonun oturumu <c>/api/mobile/auth</c>: refresh token gövdede, çerez ne okunur ne yazılır.</summary>
[Collection(ApiCollection.Name)]
public sealed class MobileAuthEndpointTests(ApiFixture fixture)
{
    private const string Auth = "/api/mobile/auth";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    private static string TokenOf(JsonElement session) => session.GetProperty("refreshToken").GetString()!;

    private async Task<(string Email, JsonElement Session)> SignInAsync()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        return (email, await LoginAsync(email));
    }

    private async Task<JsonElement> LoginAsync(string email, string password = SessionCookies.Password)
    {
        var response = await _client.PostAsJsonAsync($"{Auth}/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(SessionCookies.FindRefreshCookie(response));
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await JsonAsync(response);
    }

    private Task<HttpResponseMessage> RefreshAsync(string? refreshToken) => _client.PostAsJsonAsync($"{Auth}/refresh", new { refreshToken });

    [Fact]
    public async Task Login_ReturnsTheRefreshTokenInTheBody_AndOnlyItsHashIsStored()
    {
        var (_, session) = await SignInAsync();

        Assert.Equal(["accessToken", "expiresIn", "refreshToken", "userId"], session.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(1, await SessionCookies.CountStoredAsync(fixture, TokenOf(session)));
        var me = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(me)).StatusCode);
    }

    [Fact]
    public async Task Register_SignsInToo()
    {
        var response = await _client.PostAsJsonAsync($"{Auth}/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local", password = SessionCookies.Password, firstName = "Ahmet", lastName = "Yılmaz",
            preferredDistrictId = fixture.SeededDistrictId, isAdult = true,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(SessionCookies.FindRefreshCookie(response));
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(TokenOf(await JsonAsync(response)))).StatusCode);
    }

    [Fact]
    public async Task Refresh_GivesANewToken_AndUsingTheOldOneAgainEndsTheSession()
    {
        var (_, session) = await SignInAsync();
        var refreshed = await RefreshAsync(TokenOf(session));
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Null(SessionCookies.FindRefreshCookie(refreshed));
        var newest = TokenOf(await JsonAsync(refreshed));
        Assert.NotEqual(TokenOf(session), newest);

        (await MatchScenario.AssertProblemAsync(await RefreshAsync(TokenOf(session)), HttpStatusCode.Unauthorized, "auth.refresh_invalid")).Dispose();
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(newest)).StatusCode);
    }

    /// <summary>
    /// Sitedeki bir XSS'in yolu kapalı: tarayıcının çerezi buraya gelse bile (yolu farklı, zaten gelmez) token'a çevrilemez.
    /// </summary>
    [Theory]
    [InlineData("refresh")]
    [InlineData("logout")]
    public async Task TheBrowsersCookie_IsNeverRead(string action)
    {
        var (_, _, registered) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var cookie = SessionCookies.RefreshCookie(registered);
        Assert.False(Auth.StartsWith(cookie.Path.Value!, StringComparison.Ordinal));

        var request = new HttpRequestMessage(HttpMethod.Post, $"{Auth}/{action}") { Content = JsonContent.Create(new { }) };
        request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie.Value.Value}");
        var response = await _client.SendAsync(request);

        Assert.Equal(action == "refresh" ? HttpStatusCode.Unauthorized : HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(SessionCookies.FindRefreshCookie(response));
        // Çerez tüketilmedi, oturum da bitmedi: aynı değer hâlâ yeniliyor.
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(cookie.Value.Value)).StatusCode);
    }

    [Fact]
    public async Task Logout_EndsOnlyThisPhonesSession_AndIsAlways204()
    {
        var (email, phone) = await SignInAsync();
        var tablet = await LoginAsync(email);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsJsonAsync($"{Auth}/logout", new { refreshToken = TokenOf(phone) })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsJsonAsync($"{Auth}/logout", new { refreshToken = "bilinmeyen" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(TokenOf(phone))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(TokenOf(tablet))).StatusCode);
    }

    [Fact]
    public async Task ChangingThePassword_KeepsThisPhoneSignedIn_AndClosesTheOthers()
    {
        var (email, phone) = await SignInAsync();
        var tablet = await LoginAsync(email);
        var body = new { currentPassword = SessionCookies.Password, newPassword = "yenihalisaha2", refreshToken = TokenOf(phone) };
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.PostAsJsonAsync($"{Auth}/password", body)).StatusCode); // access token'sız

        var request = new HttpRequestMessage(HttpMethod.Post, $"{Auth}/password") { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", phone.GetProperty("accessToken").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(request)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(TokenOf(phone))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(TokenOf(tablet))).StatusCode);
    }

    [Fact]
    public async Task LoginSharesTheQuotaWithTheSite()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:Auth:PermitLimit", "2"));
        using var client = factory.CreateClient();
        var wrong = new { email = "yok@test.local", password = "yanlis-parola" };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"{Auth}/login", wrong)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync($"{Auth}/login", wrong)).StatusCode);
    }

    [Fact]
    public void TheContracts_DoNotPrintSecrets()
    {
        var printed = $"{new Contracts.Auth.MobileAuthResponse(Guid.Empty, "gizli", 1, "gizli")}{new Contracts.Auth.MobileSessionRequest("gizli")}"
            + new Contracts.Auth.MobileChangePasswordRequest("gizli", "gizli", "gizli");
        Assert.DoesNotContain("gizli", printed);
    }
}
