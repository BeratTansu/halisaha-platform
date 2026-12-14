using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Admin;

/// <summary>
/// Dilim 26 Parti 2 uçtan uca: Emre, maçına katıldığı Mert'i bildirir; admin Mert'i askıya alır. Mert'in açtığı maç iptal olur, giriş 403
/// (yalnızca parola doğruysa), yenileme 401, kodla aramada ve arkadaş listesinde yok, parola sıfırlama maili gitmez. Admin askıyı
/// kaldırınca her şey döner. Admin uçları yalnızca Admin rolüne.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SuspensionEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private RecordingEmailTransport Mailbox => _scene.Services.GetRequiredService<RecordingEmailTransport>();

    private sealed record Account(Guid UserId, string Email, string Token, string Cookie);

    private async Task<Account> RegisterAsync()
    {
        var (email, userId, _) = await SessionCookies.RegisterAsync(_scene.Client, fixture.SeededDistrictId);
        var login = await SessionCookies.LoginAsync(_scene.Client, email);
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
        return new Account(userId, email, token, SessionCookies.RefreshCookie(login).Value.Value!);
    }

    private async Task<string> AdminTokenAsync()
    {
        var admin = await RegisterAsync();
        await fixture.MakeAdminAsync(admin.UserId);
        var login = await SessionCookies.LoginAsync(_scene.Client, admin.Email);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private Task<HttpResponseMessage> RefreshAsync(string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={cookie}");
        return _scene.Client.SendAsync(request);
    }

    [Fact]
    public async Task AdminEndpoints_AreForAdminsOnly()
    {
        var mert = await RegisterAsync();
        var urls = new[]
        {
            ("GET", $"/api/admin/users/{mert.UserId}/suspension-preview"),
            ("POST", $"/api/admin/users/{mert.UserId}/suspension"),
            ("DELETE", $"/api/admin/users/{mert.UserId}/suspension"),
            ("GET", "/api/admin/suspensions"),
        };

        foreach (var (method, url) in urls)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.SendAsync(method, url, null, new { note = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _scene.SendAsync(method, url, mert.Token, new { note = "x" })).StatusCode);
        }
    }

    [Fact]
    public async Task SuspendAndLift_EndToEnd()
    {
        var admin = await AdminTokenAsync();
        var ahmet = await RegisterAsync();
        var mert = await RegisterAsync();
        var emre = await RegisterAsync();
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        var mertsCode = await _scene.CodeOfAsync(mert.Token);
        var mertsMatch = await _scene.CreateMatchAsync(mert.Token);
        await _scene.JoinAsync(mertsMatch, mert.Token, emre.Token);
        // Emre aynı maçta (B6); bildir = engel, Ahmet'in Mert'le arkadaşlığına dokunmaz.
        Assert.Equal(HttpStatusCode.NoContent,
            (await _scene.SendAsync("POST", "/api/reports", emre.Token, new { userId = mert.UserId, reason = "Harassment", note = "Hakaret." })).StatusCode);
        Assert.Contains(mert.UserId, await _scene.FriendIdsAsync(ahmet.Token));

        // Admin kartta "1 açık bildirim" görür; alt sayfa sonucu önceden söyler.
        using (var reports = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/admin/reports?status=open", admin)))
        {
            var card = reports.RootElement.EnumerateArray().Single(r => r.GetProperty("reportedId").GetGuid() == mert.UserId);
            Assert.Equal((1, false), (card.GetProperty("reportedOpenReports").GetInt32(), card.GetProperty("reportedSuspended").GetBoolean()));
        }

        using (var preview = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/admin/users/{mert.UserId}/suspension-preview", admin)))
        {
            Assert.Equal((1, 1, 0), (preview.RootElement.GetProperty("openReports").GetInt32(),
                preview.RootElement.GetProperty("matchesToCancel").GetInt32(), preview.RootElement.GetProperty("matchesToLeave").GetInt32()));
        }

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/admin/users/{mert.UserId}/suspension", admin, new { note = "  " }), HttpStatusCode.BadRequest, "suspension.note_required");

        var suspended = await _scene.SendAsync("POST", $"/api/admin/users/{mert.UserId}/suspension", admin, new { note = "Hakaret, bir bildirim." });
        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        using (var result = await MatchScenario.ReadJsonAsync(suspended))
        {
            Assert.Equal((1, 0, 1), (result.RootElement.GetProperty("cancelledMatches").GetInt32(),
                result.RootElement.GetProperty("leftMatches").GetInt32(), result.RootElement.GetProperty("reviewedReports").GetInt32()));
        }

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/admin/users/{mert.UserId}/suspension", admin, new { note = "Tekrar." }), HttpStatusCode.Conflict, "suspension.already_active");

        // Mert: doğru parolayla 403 ve itiraz adresi; yanlış parolayla her zamanki 401; yenileme 401; sıfırlama maili yok.
        using (var forbidden = await MatchScenario.AssertProblemAsync(await SessionCookies.LoginAsync(_scene.Client, mert.Email), HttpStatusCode.Forbidden, "account.suspended"))
        {
            Assert.Equal("destek@halisaha.test", forbidden.RootElement.GetProperty("supportEmail").GetString());
        }

        await MatchScenario.AssertProblemAsync(await SessionCookies.LoginAsync(_scene.Client, mert.Email, "yanlis-parola"), HttpStatusCode.Unauthorized, "auth.invalid_credentials");
        await MatchScenario.AssertProblemAsync(await RefreshAsync(mert.Cookie), HttpStatusCode.Unauthorized, "auth.refresh_invalid");
        Assert.Equal(HttpStatusCode.Accepted, (await _scene.Client.PostAsJsonAsync("/api/auth/password/forgot", new { email = mert.Email })).StatusCode);

        var mail = Assert.Single(await Mailbox.WaitForAsync(mert.Email));
        Assert.Equal("account-suspended", mail.Kind);

        // Maç iptal; Emre bildirim aldı. Ahmet Mert'i ne kodla ne arkadaş listesinde görür.
        using (var match = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{mertsMatch}", ahmet.Token)))
        {
            Assert.Equal("Cancelled", match.RootElement.GetProperty("state").GetString());
        }

        Assert.Contains("MatchCancelled", await _scene.NotificationTypesAsync(emre.Token));
        Assert.Equal(HttpStatusCode.NotFound, (await _scene.RequestFriendAsync(emre.Token, mertsCode)).StatusCode);
        Assert.DoesNotContain(mert.UserId, await _scene.FriendIdsAsync(ahmet.Token));

        // Elde kalan token ile yazma işi: etkin profil yok (403).
        await MatchScenario.AssertProblemAsync(await _scene.RequestFriendAsync(mert.Token, await _scene.CodeOfAsync(emre.Token)), HttpStatusCode.Forbidden, "profile.required");

        using (var listed = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/admin/suspensions", admin)))
        {
            var row = listed.RootElement.EnumerateArray().Single(s => s.GetProperty("userId").GetGuid() == mert.UserId);
            Assert.Equal(("Hakaret, bir bildirim.", 1), (row.GetProperty("note").GetString(), row.GetProperty("reportCount").GetInt32()));
        }

        // Kaldır: her şey döner, iptal edilen maç dönmez.
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/admin/users/{mert.UserId}/suspension", admin)).StatusCode);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("DELETE", $"/api/admin/users/{mert.UserId}/suspension", admin), HttpStatusCode.Conflict, "suspension.not_active");
        Assert.Equal(HttpStatusCode.OK, (await SessionCookies.LoginAsync(_scene.Client, mert.Email)).StatusCode);
        Assert.Contains(mert.UserId, await _scene.FriendIdsAsync(ahmet.Token));
        Assert.Equal("account-restored", (await Mailbox.WaitForAsync(mert.Email, 2))[1].Kind);
        using (var match = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{mertsMatch}", ahmet.Token)))
        {
            Assert.Equal("Cancelled", match.RootElement.GetProperty("state").GetString());
        }
    }

    [Fact]
    public async Task UnknownPlayer_Is404_AndAnAdminCannotBeSuspended()
    {
        var admin = await AdminTokenAsync();

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/admin/users/{Guid.NewGuid()}/suspension", admin, new { note = "x" }), HttpStatusCode.NotFound, "player.not_found");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/admin/users/{Guid.NewGuid()}/suspension-preview", admin), HttpStatusCode.NotFound, "player.not_found");
    }
}
