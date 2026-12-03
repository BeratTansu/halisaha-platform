using Bunit;
using Halisaha.Web.Components;
using Halisaha.Web.Session;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Oturum düşünce kaldığın yere dönüş (karar 3B). Ahmet Mert'in maçına bakarken oturumu biter: giriş sayfasına
/// maçın adresiyle gider; giriş yapınca Login onu oraya geri götürür.
/// </summary>
public sealed class SessionWatcherTests : PageTestContext
{
    [Fact]
    public async Task AnEndedSession_GoesToSignIn_CarryingTheCurrentPage()
    {
        SignIn();
        Navigation.NavigateTo("/matches/7?tab=kadro");
        Render<SessionWatcher>();
        Coordinator.Result = (RefreshOutcome.Rejected, null);

        await Services.GetRequiredService<SessionRefresher>().RefreshAsync();

        Assert.Equal("/login?expired=true&returnUrl=%2Fmatches%2F7%3Ftab%3Dkadro", CurrentPath);
    }

    [Fact]
    public async Task OnTheSignInPageItself_NothingHappens()
    {
        SignIn();
        Navigation.NavigateTo("/login?returnUrl=%2Fmatches%2F7");
        Render<SessionWatcher>();
        Coordinator.Result = (RefreshOutcome.Rejected, null);

        await Services.GetRequiredService<SessionRefresher>().RefreshAsync();

        Assert.Equal("/login?returnUrl=%2Fmatches%2F7", CurrentPath);
    }

    [Fact]
    public async Task AVisitorWithoutASession_IsNotSentAnywhere()
    {
        // Açılıştaki geri yükleme çerezsiz ziyaretçide reddedilir: bu "oturumun bitti" değildir.
        Navigation.NavigateTo("/");
        Render<SessionWatcher>();
        Coordinator.Result = (RefreshOutcome.Rejected, null);

        await Services.GetRequiredService<SessionRefresher>().RefreshAsync();

        Assert.Equal("/", CurrentPath);
    }

    [Theory]
    [InlineData(null, false, "/login")]
    [InlineData("/", true, "/login?expired=true")]
    [InlineData("/matches/7", false, "/login?returnUrl=%2Fmatches%2F7")]
    [InlineData("//sahte-halisaha.com", true, "/login?expired=true")]
    public void TheSignInAddress_CarriesOnlySafeReturnAddresses(string? returnUrl, bool expired, string expected)
    {
        Assert.Equal(expected, LoginAddress.For(returnUrl, expired));
    }
}
