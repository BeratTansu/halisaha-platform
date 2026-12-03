using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.Session;

/// <summary>Girişten sonra dönüş adresi (Dilim 12, karar 3B): yalnızca uygulamanın kendi sayfaları; açık yönlendirme yok.</summary>
public sealed class ReturnUrlTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/matches/3f2a9c1e-5b7d-4e8a-9c21-7d4e5f6a8b90")]
    [InlineData("/matches/search?when=today")]
    [InlineData("/me/matches#upcoming")]
    public void AppPages_AreKept(string url)
    {
        Assert.Equal(url, ReturnUrl.Sanitize(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://sahte-halisaha.com/giris")] // tam adres
    [InlineData("//sahte-halisaha.com")]             // tarayıcı bunu https://sahte-halisaha.com sayar
    [InlineData("/\\sahte-halisaha.com")]            // bazı tarayıcılar \'yi / sayar
    [InlineData("/\t/sahte-halisaha.com")]           // tarayıcı sekme karakterini silip // yapar
    [InlineData("/\n/sahte-halisaha.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("matches/1")]                        // göreli ama / ile başlamıyor
    [InlineData(" /matches/1")]
    public void AnythingElse_GoesHome(string? url)
    {
        Assert.Equal("/", ReturnUrl.Sanitize(url));
    }
}
