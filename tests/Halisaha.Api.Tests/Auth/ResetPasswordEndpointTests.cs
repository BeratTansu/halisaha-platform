using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// <c>POST /api/auth/password/reset</c> uçtan uca, maildeki gerçek bağlantıyla (Dilim 23a, Karar 29): yeni parola girer, eskisi
/// girmez; telefondaki de dizüstündeki de bütün oturumlar kapanır; bağlantı bir kez çalışır; kilitli hesap açılır.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class ResetPasswordEndpointTests(ApiFixture fixture)
{
    private const string NewPassword = "yeniparola2";

    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private RecordingEmailTransport Mailbox => fixture.Factory.Services.GetRequiredService<RecordingEmailTransport>();

    [GeneratedRegex(@"/reset-password\?user=(?<user>[0-9a-f-]{36})&token=(?<token>\S+)")]
    private static partial Regex LinkPattern();

    /// <summary>Mert şifresini unutur, maildeki bağlantıyı açar: bağlantıdaki kullanıcı ve token.</summary>
    private async Task<(Guid UserId, string Token)> LinkFromTheMailAsync(string email)
    {
        var sentBefore = Mailbox.SentTo(email).Count;
        await _client.PostAsJsonAsync("/api/auth/password/forgot", new { email });
        var mail = (await Mailbox.WaitForAsync(email, sentBefore + 1))[^1];
        var match = LinkPattern().Match(mail.TextBody);
        Assert.True(match.Success, mail.TextBody);
        return (Guid.Parse(match.Groups["user"].Value), Uri.UnescapeDataString(match.Groups["token"].Value));
    }

    private Task<HttpResponseMessage> ResetAsync(object body) => _client.PostAsJsonAsync("/api/auth/password/reset", body);

    private Task<HttpResponseMessage> ResetAsync(Guid userId, string token, string newPassword = NewPassword) =>
        ResetAsync(new { userId, token, newPassword });

    private Task<HttpResponseMessage> RefreshAsync(string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie}");
        return _client.SendAsync(request);
    }

    [Fact]
    public async Task ThroughTheMail_TheNewPasswordSignsIn_AndEverySessionEnds()
    {
        var (email, mertId, registration) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var phone = SessionCookies.RefreshCookie(registration).Value.Value!;
        var laptop = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_client, email)).Value.Value!;
        var (userId, token) = await LinkFromTheMailAsync(email);

        Assert.Equal(mertId, userId);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(userId, token)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_client, email, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SessionCookies.LoginAsync(_client, email)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(phone)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(laptop)).StatusCode);
    }

    [Fact]
    public async Task TheSameLinkTwice_IsRefused()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var (userId, token) = await LinkFromTheMailAsync(email);
        await ResetAsync(userId, token);

        var again = await ResetAsync(userId, token, "baskaparola3");

        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Contains("auth.invalid_reset_token", await again.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_client, email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task AWeakPassword_IsAFieldError_AndTheLinkStillWorks()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var (userId, token) = await LinkFromTheMailAsync(email);

        var weak = await ResetAsync(userId, token, "sadeceharf");

        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var body = await weak.Content.ReadAsStringAsync();
        Assert.Contains("validation.failed", body, StringComparison.Ordinal);
        Assert.Contains("newPassword", body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(userId, token)).StatusCode);
    }

    [Fact]
    public async Task ATamperedLink_IsRefused_WithoutSayingWhy()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var (userId, token) = await LinkFromTheMailAsync(email);

        foreach (var (user, bad) in new[] { (userId, token[..^4]), (userId, "uydurma"), (Guid.NewGuid(), token) })
        {
            var response = await ResetAsync(user, bad);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("auth.invalid_reset_token", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_client, email)).StatusCode); // eski parola duruyor
    }

    [Fact]
    public async Task ALockedAccount_CanSignInRightAfterTheReset()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await SessionCookies.LoginAsync(_client, email, "yanlisparola9");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await SessionCookies.LoginAsync(_client, email)).StatusCode);
        var (userId, token) = await LinkFromTheMailAsync(email);

        await ResetAsync(userId, token);

        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_client, email, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task ChangingThePassword_KillsAnUnusedLink() // bağlantı mailde dururken parola başka yoldan değişirse
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var (userId, token) = await LinkFromTheMailAsync(email);
        var accessToken = (await (await SessionCookies.LoginAsync(_client, email)).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("accessToken").GetString();
        using var change = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password")
        {
            Content = JsonContent.Create(new { currentPassword = SessionCookies.Password, newPassword = "degisti4" }),
        };
        change.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(change)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(userId, token)).StatusCode);
    }

    [Fact]
    public async Task MissingOrMalformedFields_Are400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(new { userId = Guid.NewGuid(), token = "", newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(new { userId = "mert", token = "x", newPassword = NewPassword })).StatusCode);
    }
}
