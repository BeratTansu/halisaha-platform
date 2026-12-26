using Bunit;
using Halisaha.Web.Components;
using Halisaha.Web.Device;
using Halisaha.Web.Pages;
using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Telefon uygulamasının açılışı.</summary>
public sealed class DeviceStartTests : PageTestContext
{
    private static readonly (RefreshOutcome, AuthResponse?) SignedIn = (RefreshOutcome.Refreshed, new AuthResponse(Guid.NewGuid(), "token", 900));

    private IRenderedComponent<DeviceStart> Start() => Render<DeviceStart>(p => p.AddChildContent("<p id=\"app\">uygulama</p>"));

    [Fact]
    public void NothingIsDrawn_UntilTheSessionIsBack()
    {
        (Coordinator.Result, Coordinator.Gate) = (SignedIn, new TaskCompletionSource());
        var page = Start();
        Assert.Empty(page.FindAll("#app"));

        Coordinator.Gate.SetResult();
        page.WaitForElement("#app");
        Assert.Equal("/", CurrentPath); // Home oturumu görüp ana sayfaya götürür
    }

    [Fact]
    public void WithoutASession_AppAndSignOut_LandAtHomeAsAGuest_ButALinkKeepsItsPage()
    {
        Services.AddSingleton<IRefreshTokenVault>(new FakeVault());
        var home = Render<Home>(); // çıkış yapan da buraya gelir
        Assert.Equal("/home", CurrentPath);
        Assert.Empty(home.FindAll(".landing-brand"));

        Navigation.NavigateTo("/t/abc");
        Start().WaitForElement("#app");
        Assert.Equal("/t/abc", CurrentPath);
    }

    [Fact]
    public void WithoutInternet_ItAsksToTryAgain_InsteadOfLookingSignedOut()
    {
        Coordinator.Result = (RefreshOutcome.Unavailable, null);
        var page = Start();
        Assert.Contains("Bağlantı yok", page.WaitForElement("h1").TextContent);

        Coordinator.Result = SignedIn;
        page.Find("button").Click();
        page.WaitForElement("#app");
    }

    [Fact]
    public void ALinkThatCameBeforeOrAfter_OpensItsPage()
    {
        var links = new AppLinks(new SiteAddress(new Uri("https://halisaha.test/")));
        Services.AddSingleton(links);
        links.Open("https://halisaha.test/matches/7");
        var page = Render<AppLinkListener>();
        Assert.Equal("/matches/7", CurrentPath);

        links.Open("https://halisaha.test/o/9");
        page.WaitForAssertion(() => Assert.Equal("/o/9", CurrentPath));
    }
}
