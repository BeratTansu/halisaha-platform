using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.JSInterop;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Profil (karar 2): oyuncu kodu ve kopyala düğmesi, çıkış.</summary>
public sealed class ProfilePageTests : PageTestContext
{
    private const string MeJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ahmet@example.com","firstName":"Ahmet","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":439,"name":"Kadıköy"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"K7M-4QX","rating":null,"reliability":null}}
        """;

    public ProfilePageTests()
    {
        SignIn();
        Navigation.NavigateTo("/me");
    }

    [Fact]
    public void ShowsTheProfile_InTurkish()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("K7M-4QX", page.Find("#player-code").TextContent));
        Assert.Equal("Ahmet Kaya", page.Find(".name").TextContent);
        Assert.Equal(["Forvet", "3 / 5", "Kadıköy, İstanbul"], page.FindAll("dd").Select(d => d.TextContent));
    }

    [Fact]
    public void CopyingTheCode_PutsItOnTheClipboard()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        var clipboard = JSInterop.SetupVoid("navigator.clipboard.writeText", "K7M-4QX");
        clipboard.SetVoidResult();
        var page = Render<Profile>();
        page.WaitForElement("#player-code");

        page.Find(".code-row button").Click();

        Assert.Single(clipboard.Invocations);
        Assert.Equal("Kopyalandı.", page.Find("[role=status]").TextContent);
    }

    [Fact]
    public void WithoutClipboardPermission_ItSaysHowToCopyByHand()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        JSInterop.SetupVoid("navigator.clipboard.writeText", "K7M-4QX").SetException(new JSException("NotAllowedError"));
        var page = Render<Profile>();
        page.WaitForElement("#player-code");

        page.Find(".code-row button").Click();

        Assert.StartsWith("Kopyalanamadı.", page.Find("[role=status]").TextContent);
    }

    [Fact]
    public void AnAdminWithoutAPlayerProfile_HasNoCode()
    {
        Api.On("GET api/me", HttpStatusCode.OK,
            """{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"admin@example.com","firstName":"Ada","lastName":"Admin","phoneNumber":null,"isAdmin":true,"profile":null}""");

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("Ada Admin", page.Find(".name").TextContent));
        Assert.Empty(page.FindAll("#player-code"));
    }

    [Fact]
    public void WhenTheProfileCannotLoad_ItOffersARetry()
    {
        Api.Offline = true;
        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("Profil yüklenemedi.", page.Find("[role=alert]").TextContent));

        Api.Offline = false;
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        page.Find("button.secondary:not(.sign-out)").Click();

        page.WaitForAssertion(() => Assert.Equal("K7M-4QX", page.Find("#player-code").TextContent));
    }

    [Fact]
    public void SigningOut_EndsTheSessionOnTheServer_ThenForgetsTheToken()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("POST api/auth/logout", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Render<Profile>();

        page.Find(".sign-out").Click();

        page.WaitForAssertion(() => Assert.Equal("/", CurrentPath));
        Assert.False(Tokens.IsSignedIn);
        Assert.Contains("POST api/auth/logout", Api.Routes);
    }

    [Fact]
    public void WhenSignOutCannotReachTheServer_TheUserStaysSignedIn_AndIsTold()
    {
        // Çerez tarayıcıda kaldı: token'ı silmek "çıktın" yalanı olurdu, sayfa yenilenince oturum geri gelirdi.
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        var page = Render<Profile>();
        page.WaitForElement("#player-code");
        Api.Offline = true;

        page.Find(".sign-out").Click();

        page.WaitForAssertion(() => Assert.Equal(
            "Çıkış yapılamadı. Bağlantını kontrol edip tekrar dene.", page.Find("[role=alert]").TextContent));
        Assert.True(Tokens.IsSignedIn);
        Assert.Equal("/me", CurrentPath);
    }

    [Fact]
    public void WhenTheServerRefusesSignOut_TheUserStaysSignedIn()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("POST api/auth/logout", () => FakeApi.Problem(HttpStatusCode.TooManyRequests, "system.rate_limited"));
        var page = Render<Profile>();

        page.Find(".sign-out").Click();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("[role=alert]")));
        Assert.True(Tokens.IsSignedIn);
    }

    [Fact]
    public void AnExpiredSessionWhileLoading_GoesToSignIn_AndBackToTheProfile()
    {
        // Ahmet profili açar; access token'ın süresi geçmiş, yenileme de reddedilir (30. gün).
        Api.On("GET api/me", () => FakeApi.Problem(HttpStatusCode.Unauthorized, "auth.unauthenticated"));
        Coordinator.Result = (RefreshOutcome.Rejected, null);
        Render<Components.SessionWatcher>();

        Render<Profile>();

        Assert.Equal("/login?expired=true&returnUrl=%2Fme", CurrentPath);
    }
}
