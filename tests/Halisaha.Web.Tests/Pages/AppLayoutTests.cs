using Bunit;
using Halisaha.Web.Layout;
using Halisaha.Web.Pages;
using Microsoft.AspNetCore.Components;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Giriş gerektiren sayfaların çerçevesi (karar 2 ve 3B): üç sekme, oturum yoksa kaldığın yere dönüşle giriş.</summary>
public sealed class AppLayoutTests : PageTestContext
{
    private static readonly RenderFragment Page = b => b.AddMarkupContent(0, "<p id='page'>sayfa</p>");

    [Fact]
    public void SignedIn_ShowsThePage_AndTheThreeTabs_MarkingTheCurrentOne()
    {
        SignIn();
        Navigation.NavigateTo("/me/matches");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.NotNull(layout.Find("#page"));
        Assert.Equal(["Ara", "Maçlarım", "Profil"], layout.FindAll(".tabs a").Select(a => a.TextContent));
        Assert.Equal(["/search", "/me/matches", "/me"], layout.FindAll(".tabs a").Select(a => a.GetAttribute("href")));
        // "/me" Maçlarım'ın ("/me/matches") öneki: Profil tam eşleşmeyle işaretlenir, iki sekme birden yanmaz.
        Assert.Equal(["Maçlarım"], layout.FindAll(".tabs a.active").Select(a => a.TextContent));
    }

    [Fact]
    public void OnTheProfile_OnlyProfileIsActive()
    {
        SignIn();
        Navigation.NavigateTo("/me");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.Equal(["Profil"], layout.FindAll(".tabs a.active").Select(a => a.TextContent));
    }

    [Fact]
    public void SignedOut_DrawsNothing_AndGoesToSignIn_CarryingThePage()
    {
        Navigation.NavigateTo("/me/matches");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.Empty(layout.FindAll("#page"));
        Assert.Empty(layout.FindAll(".tabs"));
        Assert.Equal("/login?returnUrl=%2Fme%2Fmatches", CurrentPath);
    }

    [Fact]
    public void WhenTheSessionGoes_TheFrameCloses()
    {
        SignIn();
        Navigation.NavigateTo("/search");
        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Tokens.Clear();

        layout.WaitForAssertion(() => Assert.Empty(layout.FindAll("#page")));
        Assert.Equal("/login?returnUrl=%2Fsearch", CurrentPath);
    }

    [Fact]
    public void MyMatches_HasTheNewMatchButton()
    {
        // Karar 2: "Maç aç" ayrı sekme değil, Maçlarım'ın içinde.
        var page = Render<MyMatches>();

        Assert.Equal("/matches/new", page.Find("a.button").GetAttribute("href"));
        Assert.Equal("Maç aç", page.Find("a.button").TextContent);
    }

    [Fact]
    public void Home_SendsASignedInUserToSearch()
    {
        SignIn();

        Render<Home>();

        Assert.Equal("/search", CurrentPath);
    }

    [Fact]
    public void Home_ShowsAVisitorTheWayIn()
    {
        var page = Render<Home>();

        Assert.Equal(["/register", "/login"], page.FindAll(".actions a").Select(a => a.GetAttribute("href")));
        Assert.Equal("/", CurrentPath);
    }
}
