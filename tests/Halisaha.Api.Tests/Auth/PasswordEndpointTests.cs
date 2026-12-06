using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// <c>POST /api/auth/password</c> uçtan uca (Dilim 17, K5): yeni parolayla giriş, eskisiyle değil; bu cihazın oturumu
/// sürer, diğer cihazınki kapanır; yanlış mevcut parola login'in sayacını artırır.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PasswordEndpointTests(ApiFixture fixture)
{
    private const string NewPassword = "yeniparola2";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private async Task<(string Email, string Token, string Cookie)> SignInAsync()
    {
        // Kayıt bir oturum açar (o da "diğer cihaz" sayılır); bu cihaz girişle açılan oturum.
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var login = await SessionCookies.LoginAsync(_client, email);
        var json = await login.Content.ReadFromJsonAsync<JsonElement>();
        return (email, json.GetProperty("accessToken").GetString()!, SessionCookies.RefreshCookie(login).Value.Value!);
    }

    [Fact]
    public async Task Change_Is204_NewPasswordSignsIn_OldOneDoesNot()
    {
        var (email, token, cookie) = await SignInAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync(token, cookie, SessionCookies.Password, NewPassword)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_client, email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SessionCookies.LoginAsync(_client, email)).StatusCode);
    }

    [Fact]
    public async Task ThisDeviceStaysSignedIn_TheLaptopIsSignedOut()
    {
        var (email, token, phone) = await SignInAsync();
        var laptop = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_client, email)).Value.Value!;

        await ChangeAsync(token, phone, SessionCookies.Password, NewPassword);

        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(phone)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(laptop)).StatusCode);
    }

    [Fact]
    public async Task WithoutTheCookie_EverySessionEnds()
    {
        var (_, token, cookie) = await SignInAsync();

        await ChangeAsync(token, cookie: null, SessionCookies.Password, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(cookie)).StatusCode);
    }

    [Fact]
    public async Task SomeoneElsesCookie_ProtectsNothing_AndTheirSessionIsUntouched()
    {
        var (_, token, mine) = await SignInAsync();
        var (_, _, theirs) = await SignInAsync();

        await ChangeAsync(token, theirs, SessionCookies.Password, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(mine)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(theirs)).StatusCode);
    }

    [Fact]
    public async Task WrongCurrentPassword_Is400_AndTheFifthLocksTheAccount()
    {
        var (email, token, cookie) = await SignInAsync();

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await MatchScenario.AssertProblemAsync(await ChangeAsync(token, cookie, "yanlisparola9", NewPassword), HttpStatusCode.BadRequest, "auth.wrong_password");
        }

        await MatchScenario.AssertProblemAsync(await ChangeAsync(token, cookie, "yanlisparola9", NewPassword), (HttpStatusCode)429, "auth.locked_out");
        await MatchScenario.AssertProblemAsync(await SessionCookies.LoginAsync(_client, email), (HttpStatusCode)429, "auth.locked_out");
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(cookie)).StatusCode); // oturum kapanmaz, yalnızca giriş kilitli
    }

    [Theory]
    [InlineData("kisa1", "newPassword")]            // politika: en az 8
    [InlineData("rakamsizparola", "newPassword")]   // politika: rakam
    [InlineData(SessionCookies.Password, "newPassword")] // eskisiyle aynı
    public async Task BadNewPassword_Is400_OnNewPassword_AndTheOldOneStillWorks(string next, string field)
    {
        var (email, token, cookie) = await SignInAsync();

        using var problem = await MatchScenario.AssertProblemAsync(await ChangeAsync(token, cookie, SessionCookies.Password, next), HttpStatusCode.BadRequest, "validation.failed");

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _));
        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_client, email)).StatusCode);
    }

    [Fact]
    public async Task Anonymous_Is401() =>
        await MatchScenario.AssertProblemAsync(await ChangeAsync(token: null, cookie: null, SessionCookies.Password, NewPassword),
            HttpStatusCode.Unauthorized, "auth.unauthenticated");

    private Task<HttpResponseMessage> ChangeAsync(string? token, string? cookie, string current, string next)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password")
        {
            Content = JsonContent.Create(new { currentPassword = current, newPassword = next }),
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie}");
        }

        return _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> RefreshAsync(string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie}");
        return _client.SendAsync(request);
    }
}
