using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Hesabı sil (Dilim 17, 17-2 B): sunucunun önizlemesini gösterir, parolayla onaylar, sonra girişe gider.</summary>
public sealed class DeleteAccountPageTests : PageTestContext
{
    // Saat: Cuma 4 Aralık 15:00 İstanbul. Maçlar Cumartesi 20:00 ve Pazar 21:30 (İstanbul).
    private const string PreviewJson = """
        {"cancelledMatches":[{"matchId":"7a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d","startsAt":"2026-12-05T17:00:00+00:00","venueName":"Kartal Arena","othersOnRoster":6}],
         "leftMatches":[{"matchId":"8b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e","startsAt":"2026-12-06T18:30:00+00:00","venueName":"Yakacık Spor","othersOnRoster":9}],
         "withdrawnApplications":2,"declinedInvitations":1,"playedMatches":14}
        """;

    public DeleteAccountPageTests()
    {
        SignIn();
        Navigation.NavigateTo("/me/delete");
    }

    private IRenderedComponent<DeleteAccount> OpenPage(string preview = PreviewJson)
    {
        Api.On("GET api/me/deletion-preview", HttpStatusCode.OK, preview);
        var page = Render<DeleteAccount>();
        page.WaitForElement("#password");
        return page;
    }

    [Fact]
    public void ShowsWhatHappensNow_InTheServersWords()
    {
        var page = OpenPage();

        var items = page.FindAll(".deletion-now li").Select(li => li.TextContent.Replace('\n', ' ')).ToList();
        Assert.Equal(3, items.Count);
        Assert.Contains("Kartal Arena maçın iptal edilir. Organizatörüsün; kadroda senden başka 6 kişi var.", items[0]);
        Assert.Contains("Yarın", page.Find(".deletion-now li.cancelled .when").TextContent);
        Assert.Contains("Yakacık Spor maçındaki yerin boşalır.", items[1]);
        Assert.Equal("2 bekleyen başvurun geri çekilir, 1 davetin reddedilir.", items[2].Trim());
        Assert.Contains("Oynadığın 14 maçın kadrosunda “Silinmiş oyuncu” görünür.", page.Find(".deletion-stays").TextContent);
    }

    /// <summary>Karar 42: takım maçı iptal olmaz, geçer; kaptanlık da.</summary>
    [Fact]
    public void TeamMatchesAndCaptaincies_AreHandedOver_NotCancelled()
    {
        var page = OpenPage("""
            {"cancelledMatches":[],"leftMatches":[],"withdrawnApplications":0,"declinedInvitations":0,"playedMatches":0,"captainOf":["Kartallar"],
             "handedOverMatches":[{"matchId":"7a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d","startsAt":"2026-12-05T17:00:00+00:00","venueName":"Kartal Arena","othersOnRoster":6}]}
            """);

        Assert.Contains("Kartal Arena takım maçı iptal olmaz, başka bir yöneticiye geçer.", page.Find("li.handed-over").TextContent);
        Assert.Equal("Kartallar takımının kaptanlığı başka bir üyeye geçer.", page.Find("li.captaincy").TextContent);
    }

    [Fact]
    public void NothingUpcoming_NoImmediateSection()
    {
        var page = OpenPage("""{"cancelledMatches":[],"leftMatches":[],"withdrawnApplications":0,"declinedInvitations":0,"playedMatches":0}""");

        Assert.Empty(page.FindAll(".deletion-now"));
        Assert.DoesNotContain("Oynadığın", page.Find(".deletion-stays").TextContent);
    }

    [Fact]
    public void Delete_SendsThePassword_ForgetsTheToken_AndGoesToLogin()
    {
        Api.On("POST api/me/deletion", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenPage();

        page.Find("#password").Change("halisaha1");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/login?deleted=true", CurrentPath));
        Assert.Equal("""{"password":"halisaha1"}""", Api.Requests.Single(r => r.Route == "POST api/me/deletion").Body);
        Assert.False(Tokens.IsSignedIn);
    }

    [Fact]
    public void WithoutAPassword_TheEmailIsTyped() // Dilim 37: yalnızca Google'la giren
    {
        Api.On("GET api/me", HttpStatusCode.OK, """{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ayse@gmail.com","firstName":"Ayşe","lastName":"Kaya","phoneNumber":null,"profile":null,"hasPassword":false}""");
        Api.On("GET api/me/deletion-preview", HttpStatusCode.OK, PreviewJson);
        Api.On("POST api/me/deletion", () => FakeApi.Problem(HttpStatusCode.BadRequest, "auth.wrong_email"));
        var page = Render<DeleteAccount>();
        page.WaitForElement("#email").Change("baska@gmail.com");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Bu, hesabının e-postası değil.", page.Markup));
        Assert.Empty(page.FindAll("#password"));
        Assert.Equal("""{"email":"baska@gmail.com"}""", Api.Requests.Single(r => r.Route == "POST api/me/deletion").Body);
    }

    [Fact]
    public void EmptyPassword_IsCaughtHere()
    {
        var page = OpenPage();

        page.Find("form").Submit();

        Assert.Equal("Parolanı yaz.", page.Find("#password-error").TextContent);
        Assert.DoesNotContain("POST api/me/deletion", Api.Routes);
    }

    [Fact]
    public void WrongPassword_StaysSignedIn_AndMarksTheField()
    {
        Api.On("POST api/me/deletion", () => FakeApi.Problem(HttpStatusCode.BadRequest, "auth.wrong_password"));
        var page = OpenPage();

        page.Find("#password").Change("yanlis");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Parola yanlış.", page.Find("#password-error").TextContent));
        Assert.True(Tokens.IsSignedIn);
        Assert.Equal("/me/delete", CurrentPath);
    }

    [Fact]
    public void AMatchChangedMeanwhile_TheListIsReadAgain()
    {
        Api.On("POST api/me/deletion", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.started"));
        var page = OpenPage();

        page.Find("#password").Change("halisaha1");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("az önce değişti", page.Find(".form-error").TextContent));
        Assert.Equal(2, Api.Routes.Count(r => r == "GET api/me/deletion-preview"));
    }

    [Fact]
    public void Admin_CannotDeleteFromHere()
    {
        Api.On("GET api/me/deletion-preview", () => FakeApi.Problem(HttpStatusCode.Forbidden, "profile.required"));

        var page = Render<DeleteAccount>();

        page.WaitForAssertion(() => Assert.Contains("buradan silinemez", page.Find(".form-error").TextContent));
        Assert.Empty(page.FindAll("form"));
    }
}
