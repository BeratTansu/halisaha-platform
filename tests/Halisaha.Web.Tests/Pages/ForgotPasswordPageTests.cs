using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Parolamı unuttum (Dilim 23a, Karar 29): istek gider, sayfa hesap olsa da olmasa da aynı cümleyi söyler.</summary>
public sealed class ForgotPasswordPageTests : PageTestContext
{
    private const string Route = "POST api/auth/password/forgot";

    private IRenderedComponent<ForgotPassword> Fill(string email)
    {
        var page = Open<ForgotPassword>("/forgot-password");
        page.Find("#email").Change(email);
        page.Find("form").Submit();
        return page;
    }

    [Fact]
    public void SendsTheAddress_ThenSaysToCheckTheMailbox_WithoutClaimingTheAccountExists()
    {
        Api.On(Route, () => new HttpResponseMessage(HttpStatusCode.Accepted));

        var page = Fill("  mert@example.com ");

        page.WaitForAssertion(() => Assert.Contains("E-postanı kontrol et", page.Find("[role=status]").TextContent));
        Assert.Equal("""{"email":"mert@example.com"}""", Assert.Single(Api.Requests).Body);
        Assert.Equal("mert@example.com", page.Find(".sent-to").TextContent);
        Assert.Contains("adresiyle bir hesap varsa", page.Find("[role=status]").TextContent);
        Assert.Empty(page.FindAll("form"));
        Assert.Equal("/login", page.Find(".switch a").GetAttribute("href"));
    }

    [Theory]
    [InlineData("  ", "E-posta adresini yaz.")]
    [InlineData("mert", "Geçerli bir e-posta adresi yaz.")]
    public void ABlankOrBrokenAddress_IsNotSent(string email, string message)
    {
        var page = Fill(email);

        Assert.Equal(message, page.Find("[role=alert]").TextContent);
        Assert.Empty(Api.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "validation.failed", "Geçerli bir e-posta adresi yaz.")]
    [InlineData(HttpStatusCode.TooManyRequests, "system.rate_limited", "Çok fazla istek yapıldı. Biraz bekleyip tekrar dene.")]
    [InlineData(HttpStatusCode.InternalServerError, "system.unexpected", "Bağlantı gönderilemedi. Biraz sonra tekrar dene.")]
    public void Refusals_HaveTheirOwnMessages_AndTheFormStays(HttpStatusCode status, string code, string message)
    {
        Api.On(Route, () => FakeApi.Problem(status, code));

        var page = Fill("mert@example.com");

        page.WaitForAssertion(() => Assert.Equal(message, page.Find("[role=alert]").TextContent));
        Assert.NotNull(page.Find("form"));
    }

    [Fact]
    public void NoConnection_SaysTheServerIsUnreachable()
    {
        Api.Offline = true;

        var page = Fill("mert@example.com");

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı.", page.Find("[role=alert]").TextContent));
    }
}
