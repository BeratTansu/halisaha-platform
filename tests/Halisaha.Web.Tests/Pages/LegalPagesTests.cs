using System.Net;
using Bunit;
using Halisaha.Web.Layout;
using Halisaha.Web.Legal;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Aydınlatma metni ve kullanım koşulları (Dilim 28): girişsiz okunur, taslak olduğu söylenir, kayıttan ve alttan ulaşılır.</summary>
public sealed class LegalPagesTests : PageTestContext
{
    private static readonly RenderFragment Page = b => b.AddMarkupContent(0, "<p id='page'>sayfa</p>");

    [Fact]
    public void BothPages_SayTheyAreDrafts_AndNeedNoServer()
    {
        var pages = new[] { Open<PrivacyNotice>("/aydinlatma").Markup, Open<TermsOfUse>("/kosullar").Markup };

        Assert.All(pages, markup =>
        {
            Assert.Contains("Bu metin taslaktır", markup, StringComparison.Ordinal);
            Assert.Contains("Hukukçu onayından geçmedi", markup, StringComparison.Ordinal);
            Assert.Contains(LegalText.Version, markup, StringComparison.Ordinal);
        });
        Assert.Empty(Api.Requests);
    }

    [Fact]
    public void WhileAPlaceholderIsLeft_TheTextStaysADraft()
    {
        // Ad, adres, sağlayıcı belli olmadan "taslak" uyarısı kaldırılamaz.
        var open = LegalText.ToBeDecided.Where(value => value.Contains('[', StringComparison.Ordinal)).ToList();

        Assert.True(LegalText.IsDraft || open.Count == 0, $"Hâlâ yer tutucu: {string.Join(", ", open)}");
    }

    [Fact]
    public void TheNotice_NamesEveryUndecidedParty()
    {
        var markup = Open<PrivacyNotice>("/aydinlatma").Markup;

        Assert.All(LegalText.ToBeDecided, value => Assert.Contains(value, markup, StringComparison.Ordinal));
        Assert.Contains(LegalText.PhoneAlertProvider, markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SignedOut_TheLinksAreAtTheBottomOfEveryPage()
    {
        var layout = Render<MainLayout>(p => p.Add(x => x.Body, Page));

        Assert.Equal(["/aydinlatma", "/kosullar"], layout.FindAll("footer a").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void SignedIn_TheLinksAreInTheProfile_NotUnderTheTabs()
    {
        SignIn();
        Api.On("GET api/me", HttpStatusCode.OK, """{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"a@test.local","firstName":"Ahmet","lastName":"Yılmaz","isAdmin":false,"profile":null}""");

        var layout = Render<MainLayout>(p => p.Add(x => x.Body, Page));
        var profile = Open<Profile>("/me");

        Assert.Empty(layout.FindAll("footer"));
        profile.WaitForAssertion(() => Assert.Equal(
            ["/me/password", "/aydinlatma", "/kosullar"], profile.FindAll(".account-links a").Select(a => a.GetAttribute("href"))));
    }

    [Fact]
    public void OnSignUp_TheTextsOpenInANewTab_SoTheFormIsNotLost()
    {
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        var page = Open<Register>("/register");
        page.Find("#email").Change("ahmet@test.local");
        page.Find("#password").Change("halisaha1");
        page.Find("#firstName").Change("Ahmet");
        page.Find("#lastName").Change("Yılmaz");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal(["/aydinlatma", "/kosullar"], page.FindAll(".legal-hint a").Select(a => a.GetAttribute("href"))));
        Assert.All(page.FindAll(".legal-hint a"), a => Assert.Equal("_blank", a.GetAttribute("target")));
    }
}
