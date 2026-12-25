using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Forms;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Kısa kayıt (Dilim 37): tek sayfa; sunucunun reddi doğru alanın altına düşer.</summary>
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
    public void AnEmptyForm_MarksTheFields_AndSendsNothing()
    {
        var page = Open<Register>("/register");

        page.Find("#email").Change("ahmet");
        page.Find("#password").Change("kisa");
        page.Find("form").Submit();

        Assert.Equal("Geçerli bir e-posta adresi yaz.", page.Find("#email-error").TextContent);
        Assert.Equal("true", page.Find("#email").GetAttribute("aria-invalid"));
        Assert.NotNull(page.Find("#password-error"));
        Assert.NotNull(page.Find("#firstName-error"));
        Assert.Equal("İl ve ilçeni seç.", page.Find("#district-error").TextContent);
        Assert.Equal(SignUpForm.AdultRule, page.Find("#adult-error").TextContent); // Karar 30-4
        Assert.DoesNotContain(RegisterRoute, Api.Routes);
    }

    [Fact]
    public void ItIsOneShortPage_WithoutPositionOrLevel()
    {
        var page = Open<Register>("/register");

        page.WaitForAssertion(() => Assert.Equal(["Seç", "Ankara", "İstanbul"], page.FindAll("#province option").Select(o => o.TextContent)));
        Assert.Empty(page.FindAll("#position, #skillLevel, .step"));
    }

    [Fact]
    public void ChoosingAProvince_LoadsItsDistricts_AndClearsAnEarlierDistrict()
    {
        var page = Open<Register>("/register");
        Fill(page);

        page.Find("#province").Change("6");

        page.WaitForAssertion(() => Assert.Equal(["Seç", "Çankaya"], page.FindAll("#district option").Select(o => o.TextContent)));
        page.Find("form").Submit();
        Assert.Equal("İl ve ilçeni seç.", page.Find("#district-error").TextContent); // Kadıköy seçimi Ankara'ya taşınmadı
        Assert.DoesNotContain(RegisterRoute, Api.Routes);
    }

    [Fact]
    public void SigningUp_SendsOneRequest_StoresTheToken_AndGoesWhereTheyWereGoing()
    {
        Api.On(RegisterRoute, HttpStatusCode.Created, TokenJson);
        var page = Open<Register>("/register?returnUrl=%2Fmatches%2F7");

        Fill(page);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/matches/7", CurrentPath));
        Assert.Equal("new-token", Tokens.AccessToken);
        var body = JsonDocument.Parse(Api.Requests.Single(r => r.Route == RegisterRoute).Body!).RootElement;
        Assert.Equal("ahmet@example.com", body.GetProperty("email").GetString());
        Assert.False(body.TryGetProperty("preferredPosition", out _));
        Assert.Equal(439, body.GetProperty("preferredDistrictId").GetInt32());
        Assert.True(body.GetProperty("isAdult").GetBoolean());
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.InternalServerError)] // forma yazılamasa da kayıt bitmiştir
    public void AKitFromTheLandingPage_IsSavedAfterSigningUp(HttpStatusCode saved)
    {
        Api.On(RegisterRoute, HttpStatusCode.Created, TokenJson);
        Api.On("PUT api/me/jersey", () => new HttpResponseMessage(saved));
        Api.On("PUT api/me/position", () => new HttpResponseMessage(saved));
        var page = Open<Register>("/register?color=White&number=10&position=Midfielder");
        Assert.Contains("10 numara, orta saha. Forman hazır.", page.Find("[data-kit]").TextContent, StringComparison.Ordinal);

        Fill(page);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/", CurrentPath));
        Assert.Equal("""{"color":"White","number":10}""", Api.Requests.Single(r => r.Route == "PUT api/me/jersey").Body);
        Assert.Single(Api.Requests, r => r.Route == "PUT api/me/position");
    }

    [Theory]
    [InlineData("/register")]
    [InlineData("/register?color=Gold&number=10")]
    public void WithoutAKit_NothingIsShown_AndNothingIsSaved(string address)
    {
        Api.On(RegisterRoute, HttpStatusCode.Created, TokenJson);
        var page = Open<Register>(address);
        Assert.Empty(page.FindAll("[data-kit]"));

        Fill(page);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/", CurrentPath));
        Assert.DoesNotContain(Api.Routes, r => r.StartsWith("PUT ", StringComparison.Ordinal));
    }

    [Theory] // Google'a giderken sayfa kapanır: seçilen forma ancak dönüş adresinde kalır
    [InlineData("/register?color=White&number=10&position=Midfielder", "/me/jersey?color=White&number=10")]
    [InlineData("/register?color=White&number=10&returnUrl=%2Fmatches%2F7", "/matches/7")] // paylaşılan maç önce gelir
    [InlineData("/register", "/")]
    public void ThroughGoogle_TheKitTravelsInTheReturnAddress(string address, string returnUrl)
    {
        Api.On("GET api/auth/options", HttpStatusCode.OK, """{"google":true}""");
        var page = Open<Register>(address);

        page.WaitForElement("[data-google]").Click();

        Assert.Equal("/api/auth/google/start?returnUrl=" + Uri.EscapeDataString(returnUrl), CurrentPath);
    }

    [Fact]
    public void ATakenEmail_MarksTheEmail_AndKeepsTheRest()
    {
        Api.On(RegisterRoute, () => FakeApi.Problem(HttpStatusCode.Conflict, "auth.email_taken"));
        var page = Open<Register>("/register");
        Fill(page);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Bu e-postayla açılmış bir hesap var.", page.Find("#email-error").TextContent));
        Assert.Equal("/login", page.Find(".hint a").GetAttribute("href"));
        Assert.Equal("439", page.Find("#district").GetAttribute("value"));
        Assert.False(Tokens.IsSignedIn);
    }

    [Fact]
    public void APasswordTheServerRejects_MarksThePasswordField()
    {
        Api.On(RegisterRoute, () => FakeApi.Problem(
            HttpStatusCode.BadRequest, "validation.failed", """{"password":["Passwords must have at least one digit."]}"""));
        var page = Open<Register>("/register");
        Fill(page);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal(SignUpForm.PasswordRule, page.Find("#password-error").TextContent));
        Assert.DoesNotContain("digit", page.Markup); // sunucunun İngilizce metni gösterilmez
    }

    [Theory]
    [InlineData("profile.district_not_found", null, "#district-error", "Bu ilçe artık listede yok. Yeniden seç.")]
    [InlineData("validation.failed", """{"isAdult":["You must confirm that you are 18 or older."]}""", "#adult-error", SignUpForm.AdultRule)]
    public void OtherRefusals_MarkTheirField(string code, string? errors, string field, string text)
    {
        Api.On(RegisterRoute, () => errors is null
            ? FakeApi.Problem(HttpStatusCode.BadRequest, code)
            : FakeApi.Problem(HttpStatusCode.BadRequest, code, errors));
        var page = Open<Register>("/register");
        Fill(page);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal(text, page.Find(field).TextContent));
    }

    [Fact]
    public void NoConnection_ShowsAMessage()
    {
        var page = Open<Register>("/register");
        Fill(page);
        Api.Offline = true;

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı.", page.Find("[role=alert]").TextContent));
    }

    [Fact]
    public void AlreadySignedIn_SkipsTheForm()
    {
        SignIn();

        Open<Register>("/register");

        Assert.Equal("/", CurrentPath);
    }

    private static void Fill(IRenderedComponent<Register> page)
    {
        page.WaitForElement("#province option[value='34']");
        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='439']");
        page.Find("#district").Change("439");
        page.Find("#email").Change("ahmet@example.com");
        page.Find("#password").Change("futbol12");
        page.Find("#firstName").Change("Ahmet");
        page.Find("#lastName").Change("Kaya");
        page.Find("#adult").Change(true);
    }
}
