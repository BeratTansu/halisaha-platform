using System.Net;
using Bunit;
using Halisaha.Web.Layout;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Giriş gerektiren sayfaların çerçevesi (karar 2 ve 3B): beş sekme, üstte ad ve zil (okunmamış sayısıyla), oturum
/// yoksa kaldığın yere dönüşle giriş.
/// </summary>
public sealed class AppLayoutTests : PageTestContext
{
    private const string UnreadCount = "GET api/me/notifications/unread-count";

    private static readonly RenderFragment Page = b => b.AddMarkupContent(0, "<p id='page'>sayfa</p>");

    [Fact]
    public void SignedIn_ShowsThePage_AndTheFiveTabs_MarkingTheCurrentOne()
    {
        SignIn();
        Navigation.NavigateTo("/teams/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f/invite");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.NotNull(layout.Find("#page"));
        Assert.Equal(["Ana sayfa", "Bul", "Maç aç", "Takımım", "Profil"], layout.FindAll(".tabs a").Select(a => a.TextContent));
        Assert.Equal(["/home", "/search", "/matches/new", "/teams", "/me"], layout.FindAll(".tabs a").Select(a => a.GetAttribute("href")));
        // Karar 42: Arkadaşlar üst şeritte, zilin solunda.
        Assert.Equal(["/friends", "/notifications"], layout.FindAll(".top-links a").Select(a => a.GetAttribute("href")));
        Assert.Equal(["Takımım"], layout.FindAll(".tabs a.active").Select(a => a.TextContent));
    }

    [Theory] // Misafir bu üçünde gezer; maçın altındakiler ve hesap sayfaları giriş ister
    [InlineData("/home", true)]
    [InlineData("/search?day=2026-12-05", true)]
    [InlineData("/matches/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f", true)]
    [InlineData("/matches/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f?x=1", true)]
    [InlineData("/matches/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f/manage", false)]
    [InlineData("/matches/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f/chat", false)]
    [InlineData("/matches/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f/rate", false)]
    [InlineData("/teams/7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f", false)]
    [InlineData("/friends", false)]
    [InlineData("/notifications", false)]
    [InlineData("/me/edit", false)]
    public void SignedOut_OnlyTheMatchPagesOpen(string url, bool opens)
    {
        Navigation.NavigateTo(url);

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.Equal(opens ? 1 : 0, layout.FindAll("#page").Count);
        Assert.Equal(opens ? 5 : 0, layout.FindAll(".tabs a").Count);
        Assert.Equal(!opens, CurrentPath.StartsWith("/login?returnUrl=", StringComparison.Ordinal));
        if (opens)
        {
            Assert.Equal(["Giriş yap"], layout.FindAll(".top-links a").Select(a => a.TextContent)); // zil ve arkadaşlar üyenin
            Assert.Equal("/login?returnUrl=" + Uri.EscapeDataString(url), layout.Find("[data-guest-sign-in]").GetAttribute("href"));
        }

        Assert.Empty(Api.Routes); // misafir için sayaç, mesaj sorulmaz
    }

    [Theory]
    [InlineData("/matches/new", "Maç açmak için giriş yap")]
    [InlineData("/teams", "Takımın için giriş yap")]
    [InlineData("/me", "Profilin için giriş yap")]
    [InlineData("/search/opponents", "Rakip bulmak için giriş yap")]
    [InlineData("/search/teams?tempo=Casual", "Takım bulmak için giriş yap")]
    public void ATabThatNeedsAnAccount_SaysWhy_AndComesBackAfterSigningIn(string url, string title)
    {
        Navigation.NavigateTo(url);

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.Empty(layout.FindAll("#page"));
        Assert.Equal(5, layout.FindAll(".tabs a").Count);
        Assert.Equal(title, layout.Find("h1").TextContent);
        Assert.Equal("/register?returnUrl=" + Uri.EscapeDataString(url), layout.Find("[data-join]").GetAttribute("href"));
        Assert.Equal("/login?returnUrl=" + Uri.EscapeDataString(url), layout.Find("[data-sign-in]").GetAttribute("href"));
        Assert.Equal(url.StartsWith("/search/", StringComparison.Ordinal) ? 1 : 0, layout.FindAll(".find-tabs").Count);
        Assert.Equal(url, CurrentPath);
    }

    [Fact]
    public void AGuestWhoMovesToAClosedPage_GoesToSignIn()
    {
        Navigation.NavigateTo("/home");
        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Navigation.NavigateTo("/friends");
        layout.Render(p => p.Add(x => x.Body, Page));

        Assert.Equal("/login?returnUrl=%2Ffriends", CurrentPath);
    }

    [Fact]
    public void AGuestWhoOpensSignIn_IsNotSentToSignInAgain()
    {
        Navigation.NavigateTo("/search");
        Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Navigation.NavigateTo("/login?returnUrl=%2Fsearch");

        Assert.Equal("/login?returnUrl=%2Fsearch", CurrentPath);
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
    public void TheBell_ShowsTheUnreadCount_AndSaysItAloud()
    {
        SignIn();
        Api.On(UnreadCount, HttpStatusCode.OK, """{"count":3}""");
        Navigation.NavigateTo("/search");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        layout.WaitForAssertion(() => Assert.Equal("3", layout.Find(".bell-count").TextContent));
        var bell = layout.Find("[data-bell]");
        Assert.Equal("Bildirimler, 3 okunmamış", bell.GetAttribute("aria-label"));
        Assert.Equal("true", layout.Find(".bell-count").GetAttribute("aria-hidden"));
    }

    [Fact]
    public void TheBell_SaysNinePlus_AboveNine()
    {
        SignIn();
        Api.On(UnreadCount, HttpStatusCode.OK, """{"count":12}""");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        layout.WaitForAssertion(() => Assert.Equal("9+", layout.Find(".bell-count").TextContent));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public void WithNothingUnread_OrNoAnswer_TheBellHasNoBadge_AndNoError(HttpStatusCode status)
    {
        SignIn();
        Api.On(UnreadCount, status, """{"count":0}""");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        layout.WaitForAssertion(() => Assert.Contains(UnreadCount, Api.Routes));
        Assert.Empty(layout.FindAll(".bell-count"));
        Assert.Empty(layout.FindAll("[role=alert]"));
        Assert.Equal("Bildirimler", layout.Find("[data-bell]").GetAttribute("aria-label"));
    }

    [Fact]
    public void MovingToAnotherPage_AsksAgain()
    {
        SignIn();
        var count = 1;
        Api.On(UnreadCount, () => FakeApi.Json(HttpStatusCode.OK, $"{{\"count\":{count}}}"));
        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));
        layout.WaitForAssertion(() => Assert.Equal("1", layout.Find(".bell-count").TextContent));

        count = 2; // arada Mert'in başvurusu kabul edildi
        Navigation.NavigateTo("/me/matches");

        layout.WaitForAssertion(() => Assert.Equal("2", layout.Find(".bell-count").TextContent));
    }

    [Fact]
    public void OnTheNotificationsPage_OnlyTheBellIsActive()
    {
        SignIn();
        Navigation.NavigateTo("/notifications");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.Empty(layout.FindAll(".tabs a.active"));
        Assert.Contains("active", layout.Find("[data-bell]").ClassList);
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
        var page = Render<MyMatches>();

        Assert.Equal("/matches/new", page.Find("a.button").GetAttribute("href"));
        Assert.Equal("Maç aç", page.Find("a.button").TextContent);
    }

    [Fact]
    public void Home_SendsASignedInUserToHisHomePage()
    {
        SignIn();

        Render<Home>();

        Assert.Equal("/home", CurrentPath);
    }

    [Fact]
    public void Home_ShowsAVisitorTheWayIn()
    {
        var page = Render<Home>();

        Assert.Equal("/login", page.Find(".landing-in").GetAttribute("href"));
        Assert.Equal(["/register?returnUrl=%2Fsearch", "/register?returnUrl=%2Fmatches%2Fnew"], page.FindAll(".landing-actions a").Select(a => a.GetAttribute("href")));
        Assert.Equal("/", CurrentPath);
    }
}
