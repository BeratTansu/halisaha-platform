using System.Net;
using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Pages;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Hazır avatar (Dilim 29): baş harfler ya da forma; seçim sayfası rengi ve numarayı gönderir.</summary>
public sealed class ChooseJerseyPageTests : PageTestContext
{
    private const string Head = """{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"mert@example.com","firstName":"Mert","lastName":"Kaya","phoneNumber":null,"showPhoneOnRoster":false,"profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":1,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},"playerCode":"HS-7K2Q-9MXA","jersey":""";

    public ChooseJerseyPageTests()
    {
        SignIn();
        Api.On("PUT api/me/jersey", () => new HttpResponseMessage(HttpStatusCode.NoContent));
    }

    [Theory]
    [InlineData("Mert K.", "MK")]
    [InlineData("+1", "+1")]
    public void WithoutAJersey_TheAvatarShowsInitials(string name, string text)
    {
        var avatar = Render<Avatar>(p => p.Add(a => a.Name, name));

        Assert.Equal(text, avatar.Find(".avatar").TextContent);
        Assert.Empty(avatar.FindAll("svg"));
    }

    [Fact]
    public void WithAJersey_ItShowsTheColorAndTheNumber()
    {
        var avatar = Render<Avatar>(p => p.Add(a => a.Name, "Mert K.").Add(a => a.Jersey, new Jersey(JerseyColor.Turquoise, 9)));

        Assert.Equal("9", avatar.Find(".jersey-number").TextContent);
        Assert.Contains("jersey-turquoise", avatar.Find(".avatar").ClassList);
    }

    [Fact]
    public void TheCurrentJersey_IsPreselected()
    {
        var page = OpenWith("""{"color":"Blue","number":7}""");

        Assert.Equal("true", page.Find("[data-color=Blue]").GetAttribute("aria-pressed"));
        Assert.Equal("7", page.Find("#number").GetAttribute("value"));
        Assert.Single(page.FindAll("[data-remove-jersey]"));
    }

    [Theory]
    [InlineData("null", "Pink", "8")] // kayıtlı forma yok: tanıtımda seçilen
    [InlineData("""{"color":"Blue","number":7}""", "Blue", "7")] // kayıtlı forma ezilmez
    public void AKitInTheAddress_FillsTheForm_OnlyWithoutASavedJersey(string saved, string color, string number)
    {
        Api.On("GET api/me", HttpStatusCode.OK, Head + saved + "}}");
        var page = Open<ChooseJersey>("/me/jersey?color=Pink&number=8");

        page.WaitForAssertion(() => Assert.Equal(number, page.Find("#number").GetAttribute("value")));
        Assert.Equal("true", page.Find($"[data-color={color}]").GetAttribute("aria-pressed"));
        Assert.DoesNotContain("PUT api/me/jersey", Api.Routes); // kendiliğinden kaydedilmez
    }

    [Fact]
    public void Saving_SendsBoth_AndGoesBackToTheProfile()
    {
        var page = OpenWith("null");
        page.Find("[data-color=Green]").Click();
        page.Find("#number").Input("23");
        Assert.Equal("23", page.Find(".jersey-preview .jersey-number").TextContent);

        page.Find("form").Submit();

        Assert.Equal("""{"color":"Green","number":23}""", Api.Requests.Last(r => r.Route == "PUT api/me/jersey").Body);
        Assert.Equal("/me?saved=jersey", CurrentPath);
        Assert.Empty(page.FindAll("[data-remove-jersey]"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("on")]
    public void ABadNumber_IsToldInPlace_AndNothingIsSent(string number)
    {
        var page = OpenWith("null");
        page.Find("#number").Input(number);

        page.Find("form").Submit();

        Assert.Equal("1 ile 99 arasında bir numara yaz.", page.Find("#number-error").TextContent);
        Assert.DoesNotContain("PUT api/me/jersey", Api.Routes);
    }

    [Fact]
    public void Removing_SendsTwoNulls()
    {
        var page = OpenWith("""{"color":"Blue","number":7}""");

        page.Find("[data-remove-jersey]").Click();

        Assert.Equal("""{"color":null,"number":null}""", Api.Requests.Last(r => r.Route == "PUT api/me/jersey").Body);
    }

    private IRenderedComponent<ChooseJersey> OpenWith(string jersey)
    {
        Api.On("GET api/me", HttpStatusCode.OK, Head + jersey + "}}");
        return Open<ChooseJersey>("/me/jersey");
    }
}
