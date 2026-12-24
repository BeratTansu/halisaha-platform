using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Giriş sayfası (Dilim 12): giriş, Türkçe hata metinleri, kaldığın yere dönüş (karar 3B).</summary>
public sealed class LoginPageTests : PageTestContext
{
    private const string LoginRoute = "POST api/auth/login";

    [Fact]
    public void SigningIn_StoresTheToken_AndReturnsToThePageAhmetWasOn()
    {
        Api.On(LoginRoute, HttpStatusCode.OK, TokenJson);
        var page = Open<Login>("/login?returnUrl=%2Fmatches%2F7");

        Fill(page, "ahmet@example.com", "futbol12");

        page.WaitForAssertion(() => Assert.Equal("/matches/7", CurrentPath));
        Assert.Equal("new-token", Tokens.AccessToken);
        Assert.Equal("""{"email":"ahmet@example.com","password":"futbol12"}""", Api.Requests.Single(r => r.Route == LoginRoute).Body);
    }

    [Theory]
    [InlineData("//sahte-halisaha.com")]
    [InlineData("https://sahte-halisaha.com/giris")]
    [InlineData(null)]
    public void AForeignOrMissingReturnAddress_GoesHome(string? returnUrl)
    {
        Api.On(LoginRoute, HttpStatusCode.OK, TokenJson);
        var page = Open<Login>(returnUrl is null ? "/login" : "/login?returnUrl=" + Uri.EscapeDataString(returnUrl));

        Fill(page, "ahmet@example.com", "futbol12");

        page.WaitForAssertion(() => Assert.Equal("/", CurrentPath));
    }

    [Fact]
    public void ASuspendedAccount_GetsTheRedBox_WithTheAppealAddress()
    {
        // Dilim 26 Parti 2 (V2 A): parola doğru, hesap askıda; sebep söylenmez.
        Api.On(LoginRoute, () => FakeApi.Problem(HttpStatusCode.Forbidden, "account.suspended", supportEmail: "destek@halisaha.test"));
        var page = Open<Login>("/login");

        Fill(page, "mert@example.com", "futbol12");

        page.WaitForElement("[data-suspended]");
        Assert.Equal("Hesabın askıya alındı.", page.Find("[data-suspended] strong").TextContent);
        Assert.Equal("mailto:destek@halisaha.test", page.Find("[data-suspended] a").GetAttribute("href"));
        Assert.Empty(page.FindAll(".form-error"));
        Assert.False(Tokens.IsSignedIn);
        Assert.Equal("/login", CurrentPath);
    }

    [Fact]
    public void AnAdmin_GoesToTheAdminArea_NotToThePlayerPageHeCameFrom()
    {
        Api.On(LoginRoute, HttpStatusCode.OK, $$"""{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","accessToken":"{{AdminToken}}","expiresIn":900}""");
        var page = Open<Login>("/login?returnUrl=%2Fmatches%2F7");

        Fill(page, "admin@example.com", "futbol12");

        page.WaitForAssertion(() => Assert.Equal("/admin", CurrentPath));
        Assert.True(Tokens.IsAdmin);
    }

    [Fact]
    public void AnAdmin_ReturnsToAnAdminPage()
    {
        Api.On(LoginRoute, HttpStatusCode.OK, $$"""{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","accessToken":"{{AdminToken}}","expiresIn":900}""");
        var page = Open<Login>("/login?returnUrl=%2Fadmin%2Fsuspensions");

        Fill(page, "admin@example.com", "futbol12");

        page.WaitForAssertion(() => Assert.Equal("/admin/suspensions", CurrentPath));
    }

    [Fact]
    public void WrongPassword_SaysSoInTurkish_ClearsThePassword_AndStays()
    {
        Api.On(LoginRoute, () => FakeApi.Problem(HttpStatusCode.Unauthorized, "auth.invalid_credentials"));
        var page = Open<Login>("/login?returnUrl=%2Fmatches%2F7");

        Fill(page, "ahmet@example.com", "yanlis12");

        page.WaitForAssertion(() => Assert.Equal("E-posta ya da parola yanlış.", page.Find("[role=alert]").TextContent));
        Assert.Equal(string.Empty, page.Find("#password").GetAttribute("value"));
        Assert.Equal("/login?returnUrl=%2Fmatches%2F7", CurrentPath); // yerinden kımıldamadı
        Assert.False(Tokens.IsSignedIn);
        Assert.Equal(0, Coordinator.Calls); // girişteki 401 yenileme tetiklemez
    }

    [Theory]
    [InlineData("auth.locked_out", HttpStatusCode.TooManyRequests, "Çok fazla hatalı deneme. Birkaç dakika sonra tekrar dene.")]
    [InlineData("system.rate_limited", HttpStatusCode.TooManyRequests, "Çok fazla deneme yapıldı. Biraz bekleyip tekrar dene.")]
    [InlineData("system.unexpected", HttpStatusCode.InternalServerError, "Giriş yapılamadı. Biraz sonra tekrar dene.")]
    public void OtherRefusals_HaveTheirOwnMessages(string code, HttpStatusCode status, string message)
    {
        Api.On(LoginRoute, () => FakeApi.Problem(status, code));
        var page = Open<Login>("/login");

        Fill(page, "ahmet@example.com", "futbol12");

        page.WaitForAssertion(() => Assert.Equal(message, page.Find("[role=alert]").TextContent));
    }

    [Fact]
    public void NoConnection_SaysTheServerIsUnreachable()
    {
        Api.Offline = true;
        var page = Open<Login>("/login");

        Fill(page, "ahmet@example.com", "futbol12");

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı.", page.Find("[role=alert]").TextContent));
    }

    [Fact]
    public void EmptyFields_AreNotSent()
    {
        var page = Open<Login>("/login");

        Fill(page, " ", string.Empty);

        Assert.Equal("E-posta ve parolanı yaz.", page.Find("[role=alert]").TextContent);
        Assert.DoesNotContain(LoginRoute, Api.Routes);
    }

    [Fact]
    public void GoogleButton_OnlyWhenTheServerHasIt_LeavesTheAppWithTheReturnAddress() // Dilim 37
    {
        Assert.Empty(Open<Login>("/login").FindAll("[data-google]"));

        Api.On("GET api/auth/options", HttpStatusCode.OK, """{"google":true}""");
        var page = Open<Login>("/login?returnUrl=%2Fmatches%2F7");
        page.WaitForElement("[data-google]").Click();

        Assert.Equal("/api/auth/google/start?returnUrl=%2Fmatches%2F7", CurrentPath);
        Assert.True(((Bunit.TestDoubles.BunitNavigationManager)Navigation).History.First().Options.ForceLoad);
    }

    [Theory]
    [InlineData("suspended", "askıya alınmış")]
    [InlineData("unverified", "doğrulamamış")]
    [InlineData("admin", "yalnızca parolayla")]
    [InlineData("<b>uydurma</b>", "tamamlanmadı")]
    public void ARefusalFromGoogle_IsExplained(string reason, string text) =>
        Assert.Contains(text, Open<Login>("/login?google=" + Uri.EscapeDataString(reason)).Find("[data-google-error]").TextContent, StringComparison.Ordinal);

    [Fact]
    public void AlreadySignedIn_SkipsTheForm()
    {
        SignIn();

        Open<Login>("/login?returnUrl=%2Fme%2Fmatches");

        Assert.Equal("/me/matches", CurrentPath);
    }

    [Fact]
    public void AfterTheSessionEnded_ItSaysSo()
    {
        var page = Open<Login>("/login?expired=true");

        Assert.Contains("Oturumun sona erdi", page.Find("[role=status]").TextContent);
    }

    [Fact]
    public void TheSignUpLink_KeepsTheReturnAddress()
    {
        var page = Open<Login>("/login?returnUrl=%2Fmatches%2F7");

        Assert.Equal("/register?returnUrl=%2Fmatches%2F7", page.Find(".switch a").GetAttribute("href"));
    }

    private static void Fill(IRenderedComponent<Login> page, string email, string password)
    {
        page.Find("#email").Change(email);
        page.Find("#password").Change(password);
        page.Find("form").Submit();
    }

    [Fact]
    public void ForgottenPassword_HasALinkUnderThePasswordField()
    {
        var page = Open<Login>("/login");

        Assert.Equal("/forgot-password", page.Find(".forgot a").GetAttribute("href"));
    }

    [Fact]
    public void AfterAReset_SaysThePasswordChanged()
    {
        var page = Open<Login>("/login?reset=true");

        Assert.Contains("Parolan değişti", page.Find("[role=status]").TextContent);
    }

    [Fact]
    public void AfterDeletingTheAccount_SaysItIsDeleted()
    {
        var page = Open<Login>("/login?deleted=true");

        Assert.Contains("Hesabın silindi", page.Find(".notice").TextContent);
    }
}
