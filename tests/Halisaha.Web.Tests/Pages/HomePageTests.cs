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

        Assert.Equal("Sahaya Gel", page.Find(".hero h1").TextContent);
        Assert.Equal("Bir adam mı lazım? Bu akşam tamamla.", page.Find(".hero p").TextContent);
    }

    [Fact]
    public void TheSignInScreen_SaysThemToo()
    {
        var page = Open<Login>("/login");

        Assert.Equal("Sahaya Gel", page.Find(".wordmark").TextContent);
        Assert.Equal("Bir adam mı lazım? Bu akşam tamamla.", page.Find(".slogan").TextContent);
    }
}
