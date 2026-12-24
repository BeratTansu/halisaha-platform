using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Profili düzenle (Dilim 17, 17-1 A): kayıtlı değerlerle açılır, tek Kaydet, sunucunun hataları alana düşer.</summary>
public sealed class EditProfilePageTests : PageTestContext
{
    private const string MeJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ahmet@example.com","firstName":"Ahmet","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Midfielder","skillLevel":3,"side":"Left","secondaryPosition":"Defender","district":{"id":440,"name":"Kartal"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"K7M-4QX","rating":null,"reliability":null}}
        """;

    public EditProfilePageTests()
    {
        SignIn();
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":6,"name":"Ankara"},{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"},{"id":440,"name":"Kartal"}]""");
        Api.On("GET api/locations/provinces/6/districts", HttpStatusCode.OK, """[{"id":70,"name":"Çankaya"}]""");
        Navigation.NavigateTo("/me/edit");
    }

    private IRenderedComponent<EditProfile> OpenPage()
    {
        var page = Render<EditProfile>();
        page.WaitForElement("#firstName");
        return page;
    }

    private static string Pressed(IRenderedComponent<EditProfile> page, string group) =>
        page.Find($"#{group} [aria-pressed='true']").TextContent;

    [Fact]
    public void OpensWithTheSavedValues()
    {
        var page = OpenPage();

        Assert.Equal(("Ahmet", "Kaya"), (page.Find("#firstName").GetAttribute("value"), page.Find("#lastName").GetAttribute("value")));
        Assert.Equal(("Orta saha", "Sol", "Defans"), (Pressed(page, "position"), Pressed(page, "side"), Pressed(page, "secondary")));
        Assert.Empty(page.FindAll("#skillLevel")); // Dilim 22: seviye seçilmez
        Assert.Equal("440", page.Find("#district").GetAttribute("value"));
        Assert.Empty(page.FindAll(".position-note"));
    }

    [Fact]
    public void ChangingThePosition_SaysWhatHappensOnTheRoster()
    {
        var page = OpenPage();

        page.Find("[data-position='Forward']").Click();

        Assert.Contains("Orta saha → Forvet", page.Find(".position-note").TextContent);
        page.Find("[data-position='Midfielder']").Click();
        Assert.Empty(page.FindAll(".position-note"));
    }

    [Fact]
    public void Save_SendsOneRequest_ThenGoesBackToTheProfile()
    {
        Api.On("PUT api/me/profile", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenPage();

        page.Find("#firstName").Change(" Ahmet Can ");
        page.Find("[data-position='Forward']").Click();
        page.Find("[data-side='Right']").Click();
        page.Find("[data-secondary='None']").Click();
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/me?saved=profile", CurrentPath));
        Assert.Equal(
            """{"firstName":"Ahmet Can","lastName":"Kaya","preferredPosition":"Forward","side":"Right","secondaryPosition":null,"preferredDistrictId":440,"showMatchRecord":false,"showProfileToFriends":true,"readReceipts":true}""",
            Api.Requests.Single(r => r.Route == "PUT api/me/profile").Body);
    }

    // Dilim 22 (N22-8): kadroda "maç · MVP" kişinin tercihi; varsayılan kapalı, işaretlenince gider.
    [Fact]
    public void TheMatchRecordChoice_StartsOff_AndIsSent()
    {
        Api.On("PUT api/me/profile", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenPage();

        Assert.False(page.Find("#show-record").HasAttribute("checked"));
        page.Find("#show-record").Change(true);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("\"showMatchRecord\":true", Api.Requests.Single(r => r.Route == "PUT api/me/profile").Body, StringComparison.Ordinal));
    }

    [Fact]
    public void Goal_HasNoSide_AndDropsTheSameSecondLine()
    {
        Api.On("PUT api/me/profile", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenPage();

        page.Find("[data-position='Defender']").Click();
        Assert.Equal("Yok", Pressed(page, "secondary")); // ikinci mevki defanstı, birinciyle aynı olamaz
        page.Find("[data-position='Goalkeeper']").Click();
        Assert.Empty(page.FindAll("#side"));
        Assert.Empty(page.FindAll("[data-secondary='Goalkeeper']"));
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/me?saved=profile", CurrentPath));
        Assert.Contains("\"side\":\"Any\"", Api.Requests.Single(r => r.Route == "PUT api/me/profile").Body, StringComparison.Ordinal);
    }

    [Fact]
    public void ServerRejectsTheSecondLine_TheFieldIsMarked()
    {
        Api.On("PUT api/me/profile", () => FakeApi.Problem(HttpStatusCode.BadRequest, "profile.invalid_secondary_position"));
        var page = OpenPage();

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("İkinci mevki birinciden farklı olmalı.", page.Find("#secondary-error").TextContent));
    }

    [Fact]
    public void AnotherProvince_ClearsTheDistrict_AndAsksForOne()
    {
        var page = OpenPage();

        page.Find("#province").Change("6");
        page.Find("form").Submit();

        Assert.Equal("İlçeni seç.", page.Find("#district-error").TextContent);
        Assert.DoesNotContain("PUT api/me/profile", Api.Routes);
        Assert.Contains("Çankaya", page.Find("#district").TextContent);
    }

    [Fact]
    public void EmptyName_IsCaughtHere()
    {
        var page = OpenPage();

        page.Find("#lastName").Change("  ");
        page.Find("form").Submit();

        Assert.Equal("Soyadını yaz.", page.Find("#lastName-error").TextContent);
        Assert.DoesNotContain("PUT api/me/profile", Api.Routes);
    }

    [Fact]
    public void ServerRejectsTheDistrict_TheFieldIsMarked()
    {
        Api.On("PUT api/me/profile", () => FakeApi.Problem(HttpStatusCode.BadRequest, "profile.district_not_found"));
        var page = OpenPage();

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Bu ilçe artık listede yok. Yeniden seç.", page.Find("#district-error").TextContent));
        Assert.Equal("/me/edit", CurrentPath);
    }

    [Fact]
    public void Offline_SaysSo_AndStays()
    {
        var page = OpenPage();
        Api.Offline = true;

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Sunucuya ulaşılamadı", page.Find(".form-error").TextContent));
    }

    [Fact]
    public void Admin_HasNoProfileToEdit()
    {
        Api.On("GET api/me", HttpStatusCode.OK, """
            {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"admin@halisaha.local","firstName":"Halısaha","lastName":"Admin",
             "phoneNumber":null,"isAdmin":true,"profile":null}
            """);

        var page = Render<EditProfile>();

        page.WaitForAssertion(() => Assert.Equal("Bu hesabın oyuncu profili yok.", page.Find(".form-error").TextContent));
        Assert.Empty(page.FindAll("form"));
    }
}
