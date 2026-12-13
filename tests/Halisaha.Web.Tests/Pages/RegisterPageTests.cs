using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Forms;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>İki adımlı kayıt (Dilim 12, karar 1B): adım 1 tarayıcıda denetlenir, sunucunun reddi doğru adıma döner.</summary>
public sealed class RegisterPageTests : PageTestContext
{
    private const string RegisterRoute = "POST api/auth/register";

    public RegisterPageTests()
    {
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":6,"name":"Ankara"},{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"},{"id":440,"name":"Kartal"}]""");
        Api.On("GET api/locations/provinces/6/districts", HttpStatusCode.OK, """[{"id":70,"name":"Çankaya"}]""");
    }

    [Fact]
    public void AnInvalidAccountStep_StaysOnStepOne_AndSendsNothing()
    {
        var page = Open<Register>("/register");

        page.Find("#email").Change("ahmet");
        page.Find("#password").Change("kisa");
        page.Find("form").Submit();

        Assert.Contains("Adım 1 / 2", page.Find(".step").TextContent);
        Assert.Equal("Geçerli bir e-posta adresi yaz.", page.Find("#email-error").TextContent);
        Assert.Equal("true", page.Find("#email").GetAttribute("aria-invalid"));
        Assert.NotNull(page.Find("#password-error"));
        Assert.NotNull(page.Find("#firstName-error"));
        Assert.Empty(Api.Requests);
    }

    [Fact]
    public void AValidAccountStep_OpensThePlayerStep_WithProvincesInOrder()
    {
        var page = Open<Register>("/register");

        FillAccount(page);

        page.WaitForAssertion(() => Assert.Contains("Adım 2 / 2", page.Find(".step").TextContent));
        page.WaitForAssertion(() => Assert.Equal(
            ["Seç", "Ankara", "İstanbul"], page.FindAll("#province option").Select(o => o.TextContent)));
        Assert.Equal(["GET api/locations/provinces"], Api.Routes);
    }

    [Fact]
    public void ChoosingAProvince_LoadsItsDistricts_AndClearsAnEarlierDistrict()
    {
        var page = Open<Register>("/register");
        FillAccount(page);
        page.WaitForElement("#province option[value='34']");

        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='439']");
        page.Find("#district").Change("439");
        page.Find("#province").Change("6");

        page.WaitForAssertion(() => Assert.Equal(["Seç", "Çankaya"], page.FindAll("#district option").Select(o => o.TextContent)));
        page.Find("#position").Change("Forward");
        page.Find("form").Submit();
        Assert.Equal("İlçeni seç.", page.Find("#district-error").TextContent); // Kadıköy seçimi Ankara'ya taşınmadı
        Assert.DoesNotContain(RegisterRoute, Api.Routes);
    }

    [Fact]
    public void SigningUp_SendsOneRequest_StoresTheToken_AndGoesToTheProfileQuestions_CarryingTheReturnUrl()
    {
        // Dilim 22: seviye sorulmaz; kayıttan sonra profil soruları, sonra (bağlantıdan gelindiyse) maça.
        Api.On(RegisterRoute, HttpStatusCode.Created, TokenJson);
        var page = Open<Register>("/register?returnUrl=%2Fmatches%2F7");

        FillAccount(page);
        FillPlayer(page);

        page.WaitForAssertion(() => Assert.Equal("/me/setup?returnUrl=%2Fmatches%2F7", CurrentPath));
        Assert.Equal("new-token", Tokens.AccessToken);
        var body = JsonDocument.Parse(Api.Requests.Single(r => r.Route == RegisterRoute).Body!).RootElement;
        Assert.Equal("ahmet@example.com", body.GetProperty("email").GetString());
        Assert.Equal("Forward", body.GetProperty("preferredPosition").GetString());
        Assert.False(body.TryGetProperty("skillLevel", out _));
        Assert.Equal(439, body.GetProperty("preferredDistrictId").GetInt32());
        Assert.True(body.GetProperty("isAdult").GetBoolean());
    }

    [Fact]
    public void ATakenEmail_GoesBackToStepOne_MarksTheEmail_AndKeepsThePlayerChoices()
    {
        // Karar 1B: sunucu tek seferde kaydeder, "e-posta kayıtlı" ancak 2. adımda gelir.
        Api.On(RegisterRoute, () => FakeApi.Problem(HttpStatusCode.Conflict, "auth.email_taken"));
        var page = Open<Register>("/register");
        FillAccount(page);
        FillPlayer(page);

        page.WaitForAssertion(() => Assert.Contains("Adım 1 / 2", page.Find(".step").TextContent));
        Assert.Equal("Bu e-postayla açılmış bir hesap var.", page.Find("#email-error").TextContent);
        Assert.Equal("/login", page.Find(".hint a").GetAttribute("href"));
        Assert.False(Tokens.IsSignedIn);

        page.Find("#email").Change("ahmet.yilmaz@example.com");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Adım 2 / 2", page.Find(".step").TextContent));
        Assert.Equal("Forward", page.Find("#position").GetAttribute("value"));
        Assert.Equal("439", page.Find("#district").GetAttribute("value"));
    }

    [Fact]
    public void APasswordTheServerRejects_GoesBackToThePasswordField()
    {
        // Tarayıcının kuralı geçirdi ama sunucu reddetti (ör. politika sunucuda değişti): yanlış hesap açılmaz.
        Api.On(RegisterRoute, () => FakeApi.Problem(
            HttpStatusCode.BadRequest, "validation.failed", """{"password":["Passwords must have at least one digit."]}"""));
        var page = Open<Register>("/register");
        FillAccount(page);
        FillPlayer(page);

        page.WaitForAssertion(() => Assert.Contains("Adım 1 / 2", page.Find(".step").TextContent));
        Assert.Equal(Web.Forms.SignUpForm.PasswordRule, page.Find("#password-error").TextContent);
        Assert.DoesNotContain("digit", page.Markup); // sunucunun İngilizce metni gösterilmez
    }

    [Fact]
    public void AnUnknownDistrict_StaysOnStepTwo_MarkingTheDistrict()
    {
        Api.On(RegisterRoute, () => FakeApi.Problem(HttpStatusCode.BadRequest, "profile.district_not_found"));
        var page = Open<Register>("/register");
        FillAccount(page);
        FillPlayer(page);

        page.WaitForAssertion(() => Assert.Equal("Bu ilçe artık listede yok. Yeniden seç.", page.Find("#district-error").TextContent));
        Assert.Contains("Adım 2 / 2", page.Find(".step").TextContent);
    }

    [Fact]
    public void NoConnection_StaysOnStepTwo_WithAMessage()
    {
        var page = Open<Register>("/register");
        FillAccount(page);
        page.WaitForElement("#province option[value='34']");
        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='439']");
        page.Find("#position").Change("Forward");
        page.Find("#district").Change("439");
        page.Find("#adult").Change(true);
        Api.Offline = true;

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı.", page.Find("[role=alert]").TextContent));
        Assert.Contains("Adım 2 / 2", page.Find(".step").TextContent);
    }

    [Fact]
    public void SigningUpWithoutAReturnUrl_GoesToTheProfileQuestions()
    {
        Api.On(RegisterRoute, HttpStatusCode.Created, TokenJson);
        var page = Open<Register>("/register");

        FillAccount(page);
        FillPlayer(page);

        page.WaitForAssertion(() => Assert.Equal("/me/setup", CurrentPath));
        Assert.Empty(page.FindAll("#skillLevel"));
    }

    [Fact]
    public void AlreadySignedIn_SkipsTheForm()
    {
        SignIn();

        Open<Register>("/register");

        Assert.Equal("/", CurrentPath);
        Assert.Empty(Api.Requests);
    }

    [Fact]
    public void WithoutConfirmingEighteen_SendsNothing() // Karar 30-4
    {
        var page = Open<Register>("/register");
        FillAccount(page);
        page.WaitForElement("#province option[value='34']");
        page.Find("#position").Change("Forward");
        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='439']");
        page.Find("#district").Change("439");

        page.Find("form").Submit();

        Assert.Equal(SignUpForm.AdultRule, page.Find("#adult-error").TextContent);
        Assert.Equal("true", page.Find("#adult").GetAttribute("aria-invalid"));
        Assert.DoesNotContain(Api.Requests, r => r.Route == RegisterRoute);
    }

    [Fact]
    public void TheServerRefusingTheAge_MarksTheBox()
    {
        Api.On(RegisterRoute, () => FakeApi.Problem(HttpStatusCode.BadRequest, "validation.failed", """{"isAdult":["You must confirm that you are 18 or older."]}"""));
        var page = Open<Register>("/register");
        FillAccount(page);
        FillPlayer(page);

        page.WaitForAssertion(() => Assert.Equal(SignUpForm.AdultRule, page.Find("#adult-error").TextContent));
    }

    private static void FillAccount(IRenderedComponent<Register> page)
    {
        page.Find("#email").Change("ahmet@example.com");
        page.Find("#password").Change("futbol12");
        page.Find("#firstName").Change("Ahmet");
        page.Find("#lastName").Change("Kaya");
        page.Find("form").Submit();
    }

    private static void FillPlayer(IRenderedComponent<Register> page)
    {
        page.WaitForElement("#province option[value='34']");
        page.Find("#position").Change("Forward");
        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='439']");
        page.Find("#district").Change("439");
        page.Find("#adult").Change(true);
        page.Find("form").Submit();
    }
}
