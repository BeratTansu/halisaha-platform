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

    // ---- profil soruları (Dilim 22) ----

    private const string PendingJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ahmet@example.com","firstName":"Ahmet","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Defender","skillLevel":3,"side":"Any","secondaryPosition":null,"assessmentPending":true,
                    "attributes":[{"attribute":"Pace","value":3,"weight":0.25}],"district":{"id":439,"name":"Kadıköy"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"K7M-4QX","rating":null,"reliability":null}}
        """;

    private const string AssessedJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ahmet@example.com","firstName":"Ahmet","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Forward","skillLevel":4,"side":"Right","secondaryPosition":"Midfielder","assessmentPending":false,
                    "attributes":[{"attribute":"Pace","value":4,"weight":0.25},{"attribute":"Shooting","value":5,"weight":0.40}],
                    "district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},"playerCode":"K7M-4QX",
                    "rating":null,"reliability":null}}
        """;

    [Fact]
    public void Pending_AsksToCompleteTheProfile_AndCallsTheLevelProvisional()
    {
        Api.On("GET api/me", HttpStatusCode.OK, PendingJson);

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("/me/setup?from=profile", page.Find(".complete-profile a").GetAttribute("href")));
        Assert.Equal(["Defans", "3 / 5 (geçici)", "Kadıköy, İstanbul"], page.FindAll("dd").Select(d => d.TextContent));
        Assert.Empty(page.FindAll(".football .attribute-row")); // geçici özellikler gösterilmez
    }

    [Fact]
    public void Assessed_ShowsLinesAndAttributes_AndOffersToAnswerAgain()
    {
        Api.On("GET api/me", HttpStatusCode.OK, AssessedJson);

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal(["Forvet · sağ", "Orta saha", "4 / 5", "Kadıköy, İstanbul"], page.FindAll("dd").Select(d => d.TextContent)));
        Assert.Empty(page.FindAll(".complete-profile"));
        Assert.Equal(["Hız", "Şut"], page.FindAll(".football .attribute-name").Select(a => a.TextContent));
        Assert.Equal("/me/setup?from=profile", page.Find(".redo-assessment").GetAttribute("href"));
    }

    [Fact]
    public void FootballCard_LinksToTheEditPage_AndAfterSavingSaysSo()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Navigation.NavigateTo("/me?saved=profile");

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("/me/edit", page.Find(".football a.edit-profile").GetAttribute("href")));
        Assert.Equal("Profilin kaydedildi.", page.Find(".notice").TextContent);
    }

    [Fact]
    public void AccountCard_LinksToChangePassword_AndAfterwardsSaysOtherDevicesAreSignedOut()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Navigation.NavigateTo("/me?saved=password");

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("/me/password", page.Find(".account a.change-password").GetAttribute("href")));
        Assert.Contains("Diğer cihazlardaki oturumların kapandı", page.Find(".notice").TextContent);
    }

    [Fact]
    public void Player_SeesDeleteAccount_AdminDoesNot()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        var player = Render<Profile>();
        player.WaitForAssertion(() => Assert.Equal("/me/delete", player.Find(".account a.delete-account").GetAttribute("href")));

        Api.On("GET api/me", HttpStatusCode.OK, MeJson[..MeJson.IndexOf("\"profile\"", StringComparison.Ordinal)] + "\"profile\":null}");
        var admin = Render<Profile>();
        admin.WaitForAssertion(() => Assert.NotEmpty(admin.FindAll(".account a.change-password")));
        Assert.Empty(admin.FindAll(".account a.delete-account"));
    }

    // ---- telefon (Dilim 14, G2) ----

    private static string WithPhone(string phone, bool show) =>
        MeJson.Replace("\"phoneNumber\":null", $"\"phoneNumber\":\"{phone}\",\"showPhoneOnRoster\":{(show ? "true" : "false")}");

    [Fact]
    public void ThePhoneSection_StartsFromTheServer()
    {
        Api.On("GET api/me", HttpStatusCode.OK, WithPhone("0532 418 27 17", show: true));

        var page = Render<Profile>();

        page.WaitForAssertion(() => Assert.Equal("0532 418 27 17", page.Find("#phone").GetAttribute("value")));
        Assert.True(page.Find("#show-phone").HasAttribute("checked"));
        Assert.False(page.Find("#show-phone").HasAttribute("disabled"));
    }

    [Fact]
    public void Saving_SendsBoth_ThenReadsTheProfileAgain()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("PUT api/me/phone", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Render<Profile>();
        page.WaitForElement("#phone");
        Assert.True(page.Find("#show-phone").HasAttribute("disabled")); // numara yokken anahtar kilitli

        page.Find("#phone").Input("0532 418 27 17 ");
        page.Find("#show-phone").Change(true);
        page.Find(".phone form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Kaydedildi.", page.Find(".phone .notice").TextContent));
        Assert.Equal("""{"phoneNumber":"0532 418 27 17","showOnRoster":true}""", Api.Requests.Single(r => r.Route == "PUT api/me/phone").Body);
        Assert.Equal(2, Api.Routes.Count(r => r == "GET api/me"));
    }

    [Fact]
    public void ClearingTheNumber_TurnsTheSwitchOff_AndDeletesIt()
    {
        Api.On("GET api/me", HttpStatusCode.OK, WithPhone("0532 418 27 17", show: true));
        Api.On("PUT api/me/phone", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Render<Profile>();
        page.WaitForElement("#phone");

        page.Find("#phone").Input("");
        Assert.False(page.Find("#show-phone").HasAttribute("checked"));
        Assert.True(page.Find("#show-phone").HasAttribute("disabled"));
        page.Find(".phone form").Submit();

        page.WaitForAssertion(() => Assert.Contains("PUT api/me/phone", Api.Routes));
        Assert.Equal("""{"phoneNumber":null,"showOnRoster":false}""", Api.Requests.Single(r => r.Route == "PUT api/me/phone").Body);
    }

    [Fact]
    public void ABadNumber_IsExplainedUnderTheField()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("PUT api/me/phone", () => FakeApi.Problem(HttpStatusCode.BadRequest, "validation.failed", """{"phoneNumber":["bad"]}"""));
        var page = Render<Profile>();
        page.WaitForElement("#phone");

        page.Find("#phone").Input("0532-418");
        page.Find(".phone form").Submit();

        page.WaitForAssertion(() => Assert.StartsWith("Numara rakam ve boşluklardan oluşmalı", page.Find("#phone-error").TextContent));
        Assert.Equal("true", page.Find("#phone").GetAttribute("aria-invalid"));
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

    // Dilim 22: maç ve MVP sayısı profilde; kadroda görünüyorsa söylenir.
    [Fact]
    public void TheMatchRecord_IsOnTheProfile()
    {
        Api.On("GET api/me", HttpStatusCode.OK, MeJson.Replace(
            "\"reliability\":null}", "\"reliability\":null,\"matchRecord\":{\"showOnRoster\":true,\"matches\":12,\"mvps\":3}}", StringComparison.Ordinal));

        var page = Render<Halisaha.Web.Pages.Profile>();

        page.WaitForAssertion(() => Assert.Equal("12 maç · 3 kez MVP · kadroda görünüyor", page.Find("[data-record]").TextContent));
    }

}
