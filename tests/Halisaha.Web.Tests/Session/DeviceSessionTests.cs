using System.Net;
using Halisaha.Web.Api;
using Halisaha.Web.Device;
using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Session;

/// <summary>Telefonun oturumu: refresh token depoda durur, <c>/api/mobile/auth</c>'a gövdede gider.</summary>
public class DeviceSessionTests
{
    private const string Session = """{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","accessToken":"access","expiresIn":900,"refreshToken":"yeni"}""";

    private readonly FakeApi api = new();
    private readonly FakeVault vault = new();
    private readonly AccessTokenStore tokens = new();

    private DeviceRefreshCoordinator Coordinator => new(api.Client(), vault);

    private AuthClient Auth => new(api.Client(), tokens, vault);

    [Fact]
    public async Task ARefresh_SendsTheStoredToken_AndStoresTheNextOne()
    {
        vault.Token = "eski";
        api.On("POST api/mobile/auth/refresh", HttpStatusCode.OK, Session);

        var (outcome, response) = await Coordinator.RefreshAsync();

        Assert.Equal((RefreshOutcome.Refreshed, "access", "yeni"), (outcome, response!.AccessToken, vault.Token));
        Assert.Equal("""{"refreshToken":"eski"}""", api.Requests.Single().Body);
    }

    [Fact]
    public async Task WithoutAStoredToken_NothingIsSent()
    {
        Assert.Equal(RefreshOutcome.Rejected, (await Coordinator.RefreshAsync()).Outcome);
        Assert.Empty(api.Requests);
    }

    /// <summary>Uygulama girişsiz açıldı (depo boş), sonra giriş yapıldı: ilk ret, 15 dakika sonraki yenilemeye taşınmamalı.</summary>
    [Fact]
    public async Task AnImmediateRejection_IsNotRememberedForTheNextRefresh()
    {
        var refresher = new SessionRefresher(Coordinator, tokens);
        Assert.Equal(RefreshOutcome.Rejected, await refresher.RefreshAsync());

        vault.Token = "eski";
        api.On("POST api/mobile/auth/refresh", HttpStatusCode.OK, Session);
        Assert.Equal(RefreshOutcome.Refreshed, await refresher.RefreshAsync());
    }

    [Fact]
    public async Task ARejectedToken_IsForgotten()
    {
        vault.Token = "eski";
        api.On("POST api/mobile/auth/refresh", () => FakeApi.Problem(HttpStatusCode.Unauthorized, "auth.refresh_invalid"));

        Assert.Equal(RefreshOutcome.Rejected, (await Coordinator.RefreshAsync()).Outcome);
        Assert.Null(vault.Token);
    }

    [Theory]
    [InlineData("offline")]
    [InlineData("error")]
    [InlineData("page")] // otel Wi-Fi'ı giriş sayfası gösterdi: 200 ama bizim cevabımız değil
    public async Task WhenTheServerCannotBeReached_TheTokenStays(string kind)
    {
        vault.Token = "eski";
        api.Offline = kind == "offline";
        api.On("POST api/mobile/auth/refresh", () => kind == "page"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html></html>", System.Text.Encoding.UTF8, "text/html") }
            : new HttpResponseMessage(HttpStatusCode.BadGateway));

        Assert.Equal(RefreshOutcome.Unavailable, (await Coordinator.RefreshAsync()).Outcome);
        Assert.Equal("eski", vault.Token);
    }

    [Fact]
    public async Task SigningInAndOut_KeepsTheVaultInStep()
    {
        api.On("POST api/mobile/auth/login", HttpStatusCode.OK, Session);
        Assert.True((await Auth.SignInAsync("ahmet@test.local", "parola")).Succeeded);
        Assert.Equal(("yeni", true), (vault.Token, tokens.IsSignedIn));

        api.Offline = true;
        Assert.True((await Auth.SignOutAsync()).Unreachable);
        Assert.Equal(("yeni", true), (vault.Token, tokens.IsSignedIn)); // çıkış sunucuya ulaşmadı: çıkmış gibi davranma

        api.Offline = false;
        api.On("POST api/mobile/auth/logout", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.True((await Auth.SignOutAsync()).Succeeded);
        Assert.Equal(((string?)null, false), (vault.Token, tokens.IsSignedIn));
        Assert.Equal("""{"refreshToken":"yeni"}""", api.Requests[^1].Body);
    }

    [Fact]
    public async Task ChangingThePassword_NamesThisPhonesSession()
    {
        vault.Token = "bu-telefon";
        api.On("POST api/mobile/auth/password", () => new HttpResponseMessage(HttpStatusCode.NoContent));

        Assert.True((await new MeClient(api.Client(), vault).ChangePasswordAsync("eski", "yeni")).Succeeded);
        Assert.Contains("\"refreshToken\":\"bu-telefon\"", api.Requests.Single().Body);
    }

    [Fact]
    public async Task GoogleIsNotOffered_AndNotEvenAsked()
    {
        api.On("GET api/auth/options", HttpStatusCode.OK, """{"google":true}""");
        Assert.False(await Auth.IsGoogleEnabledAsync());
        Assert.True(await new AuthClient(api.Client(), tokens).IsGoogleEnabledAsync());
    }

    [Fact]
    public void TheTokenIsNotPrinted() =>
        Assert.DoesNotContain("gizli", new AuthResponse(Guid.Empty, "gizli", 1, "gizli").ToString());

    [Theory]
    [InlineData("https://halisaha.test/matches/7?x=1", "/matches/7?x=1")]
    [InlineData("https://halisaha.test/t/abc", "/t/abc")]
    [InlineData("https://halisaha.test/", null)]
    [InlineData("https://sahte.test/t/abc", null)]
    [InlineData("http://halisaha.test/t/abc", null)]
    [InlineData("https://halisaha.test//sahte.test", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData(null, null)]
    public void ALinkFromOutside_OpensOnlyOurOwnPages(string? url, string? page)
    {
        var links = new AppLinks(new SiteAddress(new Uri("https://halisaha.test/")));
        links.Open(url);
        Assert.Equal(page, links.Take());
        Assert.Null(links.Take());
    }
}
