using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Girişsiz ilk ekranlar ürünün adını ve sloganını söyler (Dilim 28).</summary>
public sealed class HomePageTests : PageTestContext
{
    [Fact]
    public void TheFirstScreen_SaysTheName_AndAsksTheQuestion()
    {
        var page = Open<Home>("/");

        Assert.Equal("Topçu Lazım", page.Find(".landing-brand").TextContent);
        Assert.Equal("Bir adammı lazım?", page.Find("h1").TextContent); // satır sonu <br>
        Assert.Contains("Bu akşam tamamla.", page.Find(".landing-hero p").TextContent, StringComparison.Ordinal);
        Assert.Single(page.FindAll(".landing-hero .open-spot"));
    }

    [Fact]
    public void TheMenu_PointsToSectionsThatExist()
    {
        var page = Open<Home>("/");

        var targets = page.FindAll(".landing-jump").Select(a => a.GetAttribute("href")![2..]).ToList();

        Assert.Equal(3, targets.Count);
        Assert.All(targets, id => Assert.Single(page.FindAll($"#{id}")));
        Assert.Equal(6, page.FindAll(".landing dt").Count);
        Assert.All(page.FindAll(".landing dd"), answer => Assert.NotEmpty(answer.TextContent));
        Assert.Contains("Örnek kadro", page.Find(".landing-balance figcaption").TextContent, StringComparison.Ordinal); // örnek olan örnek der
    }

    [Fact]
    public void ThePickedKit_GoesToSignUp()
    {
        var page = Open<Home>("/");
        Assert.Equal("/register?color=White&number=10&position=Midfielder", page.Find("[data-join-with-kit]").GetAttribute("href"));

        page.Find("[data-color=Red]").Click();
        page.Find("[data-position=Goalkeeper]").Click();
        page.Find("[data-less]").Click();

        var join = page.Find("[data-join-with-kit]");
        Assert.Equal("/register?color=Red&number=9&position=Goalkeeper", join.GetAttribute("href"));
        Assert.Equal("9 numara, kaleci: kayıt ol", join.TextContent);
        Assert.Equal("Kırmızı forma, 9 numara", page.Find("[data-kit-preview]").GetAttribute("aria-label"));
    }

    [Fact]
    public void TheNumber_StaysBetweenOneAndNinetyNine()
    {
        var page = Open<Home>("/");
        for (var i = 0; i < 10; i++)
        {
            page.Find("[data-less]").Click();
        }

        Assert.Equal("99", page.Find(".kit-count b").TextContent);
        page.Find("[data-more]").Click();
        Assert.Equal("1", page.Find(".kit-count b").TextContent);
    }

    [Fact]
    public void SomeoneSignedIn_GoesStraightToTheSearch()
    {
        SignIn();

        var page = Open<Home>("/");

        Assert.Equal("/search", CurrentPath);
        Assert.Empty(page.FindAll(".landing"));
    }

    [Fact]
    public void TheSignInScreen_SaysThemToo()
    {
        var page = Open<Login>("/login");

        Assert.Equal("Topçu Lazım", page.Find(".wordmark").TextContent);
        Assert.Equal("Bir adam mı lazım? Bu akşam tamamla.", page.Find(".slogan").TextContent);
    }
}
