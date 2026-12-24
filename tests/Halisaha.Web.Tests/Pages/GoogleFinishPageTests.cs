using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Google'dan dönüş (Dilim 37): kısa kayıt, aynı e-postalı hesapta parola, süresi dolan bilet.</summary>
public sealed class GoogleFinishPageTests : PageTestContext
{
    private const string Ticket = "GET api/auth/google/ticket";

    public GoogleFinishPageTests()
    {
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"}]""");
    }

    [Fact]
    public void ANewPerson_ConfirmsTheName_ChoosesTheDistrict_AndGoesOn()
    {
        Api.On(Ticket, HttpStatusCode.OK, """{"email":"ayse@gmail.com","firstName":"Ayşe","lastName":null,"needsPassword":false}""");
        Api.On("POST api/auth/google/register", HttpStatusCode.Created, TokenJson);
        var page = Open<GoogleFinish>("/google?returnUrl=%2Fmatches%2F7");

        Assert.Equal("Ayşe", page.WaitForElement("#firstName").GetAttribute("value"));
        page.Find("form").Submit();
        Assert.Equal("Soyadını yaz.", page.Find("#lastName-error").TextContent); // Google'da soyadı olmayabilir
        page.Find("#lastName").Change("Kaya");
        page.WaitForElement("#province option[value='34']");
        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='439']");
        page.Find("#district").Change("439");
        page.Find("#adult").Change(true);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/matches/7", CurrentPath));
        Assert.Equal("new-token", Tokens.AccessToken);
        Assert.Equal("""{"firstName":"Ayşe","lastName":"Kaya","preferredDistrictId":439,"isAdult":true}""",
            System.Text.RegularExpressions.Regex.Unescape(Api.Requests.Single(r => r.Route == "POST api/auth/google/register").Body!));
    }

    [Fact]
    public void AnExistingEmail_AsksItsPassword_AndAWrongOneStays()
    {
        Api.On(Ticket, HttpStatusCode.OK, """{"email":"ayse@gmail.com","firstName":"Ayşe","lastName":"Kaya","needsPassword":true}""");
        Api.On("POST api/auth/google/link", () => FakeApi.Problem(HttpStatusCode.Unauthorized, "auth.invalid_credentials"));
        var page = Open<GoogleFinish>("/google");

        page.WaitForElement("#password").Change("yanlis123");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Equal("Parola yanlış.", page.Find("[role=alert]").TextContent));
        Assert.Equal("/google", CurrentPath);
        Assert.Equal("/forgot-password", page.Find("[data-not-mine] a").GetAttribute("href"));

        Api.On("POST api/auth/google/link", HttpStatusCode.OK, TokenJson);
        page.Find("#password").Change("halisaha1");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Equal("/", CurrentPath));
    }

    [Fact]
    public void AnExpiredTicket_StartsOver()
    {
        Api.On(Ticket, () => FakeApi.Problem(HttpStatusCode.NotFound, "auth.google_expired"));

        var page = Open<GoogleFinish>("/google?returnUrl=%2Fmatches%2F7");

        Assert.Equal("/login?returnUrl=%2Fmatches%2F7", page.WaitForElement("[data-restart]").GetAttribute("href"));
    }
}
