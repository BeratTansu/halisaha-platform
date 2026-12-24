using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Abstractions.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// Google'la giriş uçtan uca (Dilim 37), sahte Google ile. En önemlisi güvenlik kuralı: kayıtta e-posta doğrulanmadığı için başkası
/// Ayşe'nin Gmail'iyle önceden hesap açmış olabilir; Ayşe Google'la gelince o hesaba kendiliğinden alınmaz.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class GoogleSignInEndpointTests : IDisposable
{
    private readonly ApiFixture _fixture;
    private readonly GoogleStub _google = new();
    private readonly ListLoggerProvider _logs = new();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _browser;
    private readonly string _email = $"ayse{Guid.NewGuid():N}@gmail.com";
    private readonly string _subject = $"sub-{Guid.NewGuid():N}";

    public GoogleSignInEndpointTests(ApiFixture fixture)
    {
        _fixture = fixture;
        _factory = _google.CreateFactory(fixture, builder => builder.ConfigureLogging(l => l.AddProvider(_logs)));
        _browser = GoogleStub.Browser(_factory);
        _google.Person = GoogleStub.Someone(_email, _subject);
    }

    public void Dispose()
    {
        _browser.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task ANewPerson_FillsTheShortForm_AndTheNextTimeIsSignedInAtOnce()
    {
        var back = await GoogleStub.ContinueAsync(_browser, "/matches/7");
        Assert.Equal("/google?returnUrl=%2Fmatches%2F7", back.Headers.Location!.ToString());
        Assert.Null(SessionCookies.FindRefreshCookie(back));
        Assert.Contains($"client_secret={GoogleStub.ClientSecret}", _google.LastTokenRequest);
        Assert.Contains("code_verifier=", _google.LastTokenRequest); // PKCE

        var ticket = await _browser.GetFromJsonAsync<JsonElement>("/api/auth/google/ticket");
        Assert.Equal((_email, "Ayşe", "Kaya", false), (ticket.GetProperty("email").GetString(), ticket.GetProperty("firstName").GetString(),
            ticket.GetProperty("lastName").GetString(), ticket.GetProperty("needsPassword").GetBoolean()));

        // 18 yaş onayı burada da şart; e-posta gövdeden okunmaz.
        var tooYoung = await _browser.PostAsJsonAsync("/api/auth/google/register", new { firstName = "Ayşe", lastName = "Kaya", preferredDistrictId = _fixture.SeededDistrictId });
        Assert.Equal(HttpStatusCode.BadRequest, tooYoung.StatusCode);
        var registered = await RegisterAsync(new { email = "baskasi@example.com" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        SessionCookies.RefreshCookie(registered);

        var me = await MeAsync(registered);
        Assert.Equal((_email, false, true), (me.GetProperty("email").GetString(), me.GetProperty("hasPassword").GetBoolean(),
            me.GetProperty("profile").GetProperty("needsPosition").GetBoolean()));
        Assert.Equal(HttpStatusCode.NotFound, (await _browser.GetAsync("/api/auth/google/ticket")).StatusCode); // bilet tek işlik

        var again = await GoogleStub.ContinueAsync(_browser, "/matches/7");
        Assert.Equal("/matches/7", again.Headers.Location!.ToString());
        SessionCookies.RefreshCookie(again);
    }

    [Fact]
    public async Task SECURITY_AnUnverifiedAccountWithTheSameEmail_IsNeverOpenedByGoogleAlone()
    {
        var strangersAccount = await RegisterWithPasswordAsync();

        var back = await GoogleStub.ContinueAsync(_browser);

        Assert.Equal("/google", back.Headers.Location!.ToString());
        Assert.Null(SessionCookies.FindRefreshCookie(back));
        Assert.True((await _browser.GetFromJsonAsync<JsonElement>("/api/auth/google/ticket")).GetProperty("needsPassword").GetBoolean());
        Assert.Equal(0, await LinksAsync(strangersAccount));

        // Parola bilinmeden bağlanmaz; aynı adresle ikinci hesap da açılmaz.
        await MatchScenario.AssertProblemAsync(await LinkAsync("tahmin123"), HttpStatusCode.Unauthorized, "auth.invalid_credentials");
        await MatchScenario.AssertProblemAsync(await RegisterAsync(), HttpStatusCode.Conflict, "auth.email_taken");
        Assert.Equal(0, await LinksAsync(strangersAccount));
    }

    [Fact]
    public async Task WithThePassword_ItLinks_AndTheNextTimeIsSignedInAtOnce()
    {
        var userId = await RegisterWithPasswordAsync();
        await GoogleStub.ContinueAsync(_browser);

        var linked = await LinkAsync(SessionCookies.Password);

        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        SessionCookies.RefreshCookie(linked);
        Assert.Equal(1, await LinksAsync(userId));
        Assert.Equal("/", (await GoogleStub.ContinueAsync(_browser)).Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_browser, _email)).StatusCode); // parola da çalışmaya devam eder
    }

    [Fact]
    public async Task AfterAPasswordReset_TheEmailIsProven_SoGoogleLinksByItself_ButOnlyWhenGoogleIsCertain()
    {
        var userId = await RegisterWithPasswordAsync();
        await ResetPasswordAsync(userId);

        // Gmail olmayan ve Workspace'e bağlı olmayan adres: Google onu bir kez doğrulamış, bugünkü sahibinden emin değil.
        _google.Person = GoogleStub.Someone(_email.Replace("@gmail.com", "@example.com", StringComparison.Ordinal), _subject);
        await SetEmailAsync(userId, _email.Replace("@gmail.com", "@example.com", StringComparison.Ordinal));
        Assert.Equal("/google", (await GoogleStub.ContinueAsync(_browser)).Headers.Location!.ToString());
        Assert.Equal(0, await LinksAsync(userId));

        await SetEmailAsync(userId, _email);
        _google.Person = GoogleStub.Someone(_email, _subject);
        var back = await GoogleStub.ContinueAsync(_browser);
        Assert.Equal("/", back.Headers.Location!.ToString());
        SessionCookies.RefreshCookie(back);
        Assert.Equal(1, await LinksAsync(userId));
    }

    [Fact]
    public async Task AnEmailGoogleHasNotVerified_AnAdmin_AndASuspendedPlayer_AreSentBackWithAReason()
    {
        _google.Person = GoogleStub.Someone(_email, _subject, verified: false);
        await RefusedAsync("unverified");

        var userId = await RegisterWithPasswordAsync();
        _google.Person = GoogleStub.Someone(_email, _subject);
        await GoogleStub.ContinueAsync(_browser);
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(SessionCookies.Password)).StatusCode);

        await _fixture.QueryAsync(c => c.PlayerProfiles.Where(p => p.UserId == userId)
            .ExecuteUpdateAsync(x => x.SetProperty(p => p.SuspendedAt, DateTimeOffset.UtcNow)));
        await RefusedAsync("suspended");

        await _fixture.MakeAdminAsync(userId);
        await RefusedAsync("admin");
    }

    [Theory]
    [InlineData("//sahte.example")]
    [InlineData("https://sahte.example/x")]
    [InlineData("/\\sahte.example")]
    [InlineData("/\t/sahte.example")]
    public async Task TheReturnAddress_IsOnlyEverOurOwnPage(string evil)
    {
        await GoogleStub.ContinueAsync(_browser);
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync()).StatusCode);

        Assert.Equal("/", (await GoogleStub.ContinueAsync(_browser, evil)).Headers.Location!.ToString());
    }

    [Fact]
    public async Task ACallbackThisBrowserDidNotStart_AndAForgedTicket_GetNothing()
    {
        // Saldırgan kendi dönüş adresini Ayşe'ye açtırır (giriş CSRF'i): tek kullanımlık çerez onda yok.
        var start = await _browser.GetAsync("/api/auth/google/start");
        var state = System.Web.HttpUtility.ParseQueryString(start.Headers.Location!.Query)["state"]!;
        using var ayse = GoogleStub.Browser(_factory);
        var forged = await ayse.GetAsync($"/api/auth/google/callback?code=stub&state={Uri.EscapeDataString(state)}");
        Assert.Equal("/login?google=failed", forged.Headers.Location!.ToString());
        Assert.Null(SessionCookies.FindRefreshCookie(forged));
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.StartsWith("Google sign-in did not complete", StringComparison.Ordinal));

        using var plain = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        foreach (var cookie in new[] { null, $"{GoogleTicketCookie.Name}=uydurma" })
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/google/ticket");
            if (cookie is not null)
            {
                request.Headers.Add("Cookie", cookie);
            }

            await MatchScenario.AssertProblemAsync(await plain.SendAsync(request), HttpStatusCode.NotFound, "auth.google_expired");
        }
    }

    [Fact]
    public async Task ADeletedAccount_IsNotOpenedAgain_AndAPasswordlessOneIsDeletedByTypingItsEmail()
    {
        await GoogleStub.ContinueAsync(_browser);
        var registered = await RegisterAsync();
        var token = (await registered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        await MatchScenario.AssertProblemAsync(await DeleteAsync(token, new { email = "baska@example.com" }), HttpStatusCode.BadRequest, "auth.wrong_email");
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(token, new { email = _email.ToUpperInvariant() })).StatusCode);

        // Aynı Google hesabıyla gelen artık yeni biri: eski hesaba değil, kayda gider.
        var back = await GoogleStub.ContinueAsync(_browser);
        Assert.Equal("/google", back.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync()).StatusCode);
    }

    [Fact]
    public async Task AnAccountWithAPassword_IsNotDeletedByItsEmailAlone()
    {
        await RegisterWithPasswordAsync();
        var login = await SessionCookies.LoginAsync(_browser, _email);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;

        Assert.NotEqual(HttpStatusCode.NoContent, (await DeleteAsync(token, new { email = _email })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_browser, _email)).StatusCode);
    }

    [Fact]
    public async Task TheEmail_TheGoogleId_AndTheSecret_AreNotLogged()
    {
        await GoogleStub.ContinueAsync(_browser);
        await RegisterAsync();
        await GoogleStub.ContinueAsync(_browser);

        var written = string.Join('\n', _logs.Entries.Where(e => e.Level >= LogLevel.Information).Select(e => $"{e.Message} {e.Exception}"));
        Assert.DoesNotContain(_email, written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_subject, written, StringComparison.Ordinal);
        Assert.DoesNotContain(GoogleStub.ClientSecret, written, StringComparison.Ordinal);
        Assert.DoesNotContain("code=stub", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutTheSettings_TheButtonIsOff_AndTheRestWorks()
    {
        using var client = _fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        Assert.False((await client.GetFromJsonAsync<JsonElement>("/api/auth/options")).GetProperty("google").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/auth/google/start")).StatusCode);
        Assert.True((await _browser.GetFromJsonAsync<JsonElement>("/api/auth/options")).GetProperty("google").GetBoolean());
    }

    [Theory]
    [InlineData("id", "")]
    [InlineData("", "secret")]
    public void HalfASetting_StopsTheAppAtStartup(string id, string secret)
    {
        using var factory = _fixture.CreateFactory(b => b.UseSetting("Google:ClientId", id).UseSetting("Google:ClientSecret", secret));

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("must be set together", exception.ToString(), StringComparison.Ordinal);
    }

    private async Task RefusedAsync(string reason)
    {
        var back = await GoogleStub.ContinueAsync(_browser);
        Assert.Equal($"/login?google={reason}", back.Headers.Location!.ToString());
        Assert.Null(SessionCookies.FindRefreshCookie(back));
    }

    private Task<HttpResponseMessage> RegisterAsync(object? extra = null) => _browser.PostAsJsonAsync("/api/auth/google/register", new
    {
        firstName = "Ayşe", lastName = "Kaya", preferredDistrictId = _fixture.SeededDistrictId, isAdult = true,
        email = extra is null ? null : "baskasi@example.com",
    });

    private Task<HttpResponseMessage> LinkAsync(string password) => _browser.PostAsJsonAsync("/api/auth/google/link", new { password });

    private async Task<Guid> RegisterWithPasswordAsync()
    {
        var response = await _browser.PostAsJsonAsync("/api/auth/register", new
        {
            email = _email, password = SessionCookies.Password, firstName = "Yabancı", lastName = "Biri", preferredDistrictId = _fixture.SeededDistrictId, isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid();
    }

    private async Task ResetPasswordAsync(Guid userId)
    {
        using var scope = _factory.Services.CreateScope();
        var ticket = await scope.ServiceProvider.GetRequiredService<IIdentityService>().CreatePasswordResetAsync(_email);
        var response = await _browser.PostAsJsonAsync("/api/auth/password/reset", new { userId, token = ticket!.Token, newPassword = "yeniparola2" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private Task SetEmailAsync(Guid userId, string email) => _fixture.QueryAsync(c => c.Users.Where(u => u.Id == userId)
        .ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, email).SetProperty(u => u.NormalizedEmail, email.ToUpperInvariant())));

    private Task<int> LinksAsync(Guid userId) => _fixture.QueryAsync(c => c.UserLogins.CountAsync(l => l.UserId == userId));

    private async Task<JsonElement> MeAsync(HttpResponseMessage session)
    {
        var token = (await session.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/me") { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) } };
        return await (await _browser.SendAsync(request)).Content.ReadFromJsonAsync<JsonElement>();
    }

    private Task<HttpResponseMessage> DeleteAsync(string token, object body) => _browser.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/api/me/deletion")
    {
        Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }, Content = JsonContent.Create(body),
    });
}
