using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Girişsiz ilk ekranlar ürünün adını ve sloganını söyler (Dilim 28).</summary>
public sealed class HomePageTests : PageTestContext
{
    [Fact]
    public void TheFirstScreen_SaysTheNameAndTheSlogan()
    {
        var page = Open<Home>("/");

        Assert.Equal("Topçu Lazım", page.Find(".hero h1").TextContent);
        Assert.Equal("Bir adam mı lazım? Bu akşam tamamla.", page.Find(".hero p").TextContent);
    }

    [Fact]
    public void TheShowcase_ExplainsTheProduct_WithRealScreens_AndTwoWaysToSignUp()
    {
        var page = Open<Home>("/");

        Assert.Equal(
            ["Ne işe yarar?", "Üç adımda", "İçeriden görüntüler", "Takım dengeleme", "Sık sorulanlar"],
            page.FindAll(".landing h2").Select(h => h.TextContent));
        Assert.Equal(3, page.FindAll(".landing-steps li").Count);
        Assert.Equal(5, page.FindAll(".landing-criteria li").Count);
        Assert.Equal(2, page.FindAll("a[href='/register']").Count);
        Assert.All(page.FindAll(".landing-faq details p"), p => Assert.NotEmpty(p.TextContent));
    }

    [Fact]
    public void EveryScreen_HasAFile_AndADescription()
    {
        var page = Open<Home>("/");
        var root = Path.Combine(RepositoryRoot(), "src", "Halisaha.Web", "wwwroot");

        var shots = page.FindAll(".landing-shot img");

        Assert.Equal(8, shots.Count);
        Assert.All(shots, img =>
        {
            Assert.True(File.Exists(Path.Combine(root, img.GetAttribute("src")!)), img.GetAttribute("src"));
            Assert.NotEmpty(img.GetAttribute("alt")!);
        });
    }

    [Fact]
    public void SomeoneSignedIn_GoesStraightToTheSearch()
    {
        SignIn();

        var page = Open<Home>("/");

        Assert.Equal("/search", CurrentPath);
        Assert.Empty(page.FindAll(".landing"));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Halisaha.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void TheSignInScreen_SaysThemToo()
    {
        var page = Open<Login>("/login");

        Assert.Equal("Topçu Lazım", page.Find(".wordmark").TextContent);
        Assert.Equal("Bir adam mı lazım? Bu akşam tamamla.", page.Find(".slogan").TextContent);
    }
}
