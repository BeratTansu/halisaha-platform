using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Maildeki bağlantının sayfası (Dilim 23a): kullanıcı ve token bağlantıdan, token adres çubuğundan silinir; başarıda bu
/// sekmedeki oturum da biter ve girişe gidilir; geçersiz bağlantı yeni bağlantı istemeye yönlendirir.
/// </summary>
public sealed class ResetPasswordPageTests : PageTestContext
{
    private const string Route = "POST api/auth/password/reset";
    private const string MertId = "5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
    private const string Link = $"/reset-password?user={MertId}&token=abc%2Bdef";

    private static void Submit(IRenderedComponent<ResetPassword> page, string password)
    {
        page.Find("#newPassword").Change(password);
        page.Find("form").Submit();
    }

    [Fact]
    public void TheLinkIsRead_ThenWipedFromTheAddressBar()
    {
        Open<ResetPassword>(Link);

        Assert.Equal("/reset-password", CurrentPath);
    }

    [Fact]
    public void Success_SendsTheLinkAndThePassword_EndsThisTabsSession_AndGoesToSignIn()
    {
        SignIn();
        Api.On(Route, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<ResetPassword>(Link);

        Submit(page, "yeniparola2");

        page.WaitForAssertion(() => Assert.Equal("/login?reset=true", CurrentPath));
        using var body = System.Text.Json.JsonDocument.Parse(Assert.Single(Api.Requests).Body!);
        Assert.Equal(MertId, body.RootElement.GetProperty("userId").GetString());
        Assert.Equal("abc+def", body.RootElement.GetProperty("token").GetString()); // %2B bağlantıda çözülür
        Assert.Equal("yeniparola2", body.RootElement.GetProperty("newPassword").GetString());
        Assert.False(Tokens.IsSignedIn); // sunucu bütün oturumları kapattı; bu sekme de
    }

    [Fact]
    public void AWeakPassword_IsCaughtHere_AndNotSent()
    {
        var page = Open<ResetPassword>(Link);

        Submit(page, "kisa1");

        Assert.Equal("Parola en az 8 karakter olmalı; en az bir rakam ve bir küçük harf içermeli.", page.Find("#newPassword-error").TextContent);
        Assert.Empty(Api.Requests);
    }

    [Fact]
    public void AnExpiredOrUsedLink_OffersANewOne()
    {
        Api.On(Route, () => FakeApi.Problem(HttpStatusCode.BadRequest, "auth.invalid_reset_token"));
        var page = Open<ResetPassword>(Link);

        Submit(page, "yeniparola2");

        page.WaitForAssertion(() => Assert.Contains("artık geçerli değil", page.Find(".expired-link").TextContent));
        Assert.Equal("/forgot-password", page.Find(".switch a").GetAttribute("href"));
        Assert.Empty(page.FindAll("form"));
    }

    [Fact]
    public void TheServersPasswordRule_LandsOnTheField()
    {
        Api.On(Route, () => FakeApi.Problem(HttpStatusCode.BadRequest, "validation.failed", """{"newPassword":["Passwords must have at least one digit."]}"""));
        var page = Open<ResetPassword>(Link);

        Submit(page, "yeniparola2");

        page.WaitForAssertion(() => Assert.NotNull(page.Find("#newPassword-error")));
    }

    [Theory]
    [InlineData("/reset-password")]
    [InlineData($"/reset-password?user={MertId}")]
    [InlineData("/reset-password?user=mert&token=abc")]
    [InlineData("/reset-password?user=00000000-0000-0000-0000-000000000000&token=abc")]
    public void ABrokenLink_ShowsNoForm(string url)
    {
        var page = Open<ResetPassword>(url);

        Assert.Contains("Bağlantı eksik ya da bozuk", page.Find(".broken-link").TextContent);
        Assert.Empty(page.FindAll("form"));
        Assert.Equal("/forgot-password", page.Find(".switch a").GetAttribute("href"));
    }

    [Fact]
    public void NoConnection_KeepsTheForm()
    {
        Api.Offline = true;
        var page = Open<ResetPassword>(Link);

        Submit(page, "yeniparola2");

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı.", page.Find("[role=alert]").TextContent));
        Assert.NotNull(page.Find("form"));
    }
}
