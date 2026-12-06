using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Parolayı değiştir (Dilim 17, K5): kural tarayıcıda da var; yanlış mevcut parola alanına, başarı profile döner.</summary>
public sealed class ChangePasswordPageTests : PageTestContext
{
    public ChangePasswordPageTests()
    {
        SignIn();
        Navigation.NavigateTo("/me/password");
    }

    private IRenderedComponent<ChangePassword> Fill(string current, string next)
    {
        var page = Render<ChangePassword>();
        page.Find("#currentPassword").Change(current);
        page.Find("#newPassword").Change(next);
        page.Find("form").Submit();
        return page;
    }

    [Fact]
    public void Success_PostsBoth_AndGoesBackToTheProfile()
    {
        Api.On("POST api/auth/password", () => new HttpResponseMessage(HttpStatusCode.NoContent));

        Fill("eskiparola1", "yeniparola2");

        Assert.Equal("/me?saved=password", CurrentPath);
        Assert.Equal("""{"currentPassword":"eskiparola1","newPassword":"yeniparola2"}""", Api.Requests.Single().Body);
    }

    [Theory]
    [InlineData("", "yeniparola2", "#currentPassword-error", "Mevcut parolanı yaz.")]
    [InlineData("eskiparola1", "kisa1", "#newPassword-error", "Parola en az 8 karakter olmalı; en az bir rakam ve bir küçük harf içermeli.")]
    [InlineData("eskiparola1", "eskiparola1", "#newPassword-error", "Yeni parola eskisinden farklı olmalı.")]
    public void CaughtHere_NothingIsSent(string current, string next, string selector, string message)
    {
        var page = Fill(current, next);

        Assert.Equal(message, page.Find(selector).TextContent);
        Assert.Empty(Api.Requests);
    }

    [Fact]
    public void WrongCurrentPassword_MarksThatField()
    {
        Api.On("POST api/auth/password", () => FakeApi.Problem(HttpStatusCode.BadRequest, "auth.wrong_password"));

        var page = Fill("yanlis1234", "yeniparola2");

        page.WaitForAssertion(() => Assert.Equal("Mevcut parola yanlış.", page.Find("#currentPassword-error").TextContent));
        Assert.Equal("/me/password", CurrentPath);
    }

    [Fact]
    public void LockedOut_SaysTheAccountIsLocked()
    {
        Api.On("POST api/auth/password", () => FakeApi.Problem((HttpStatusCode)429, "auth.locked_out"));

        var page = Fill("yanlis1234", "yeniparola2");

        page.WaitForAssertion(() => Assert.Contains("kilitli", page.Find(".form-error").TextContent));
    }

    [Fact]
    public void ServerPolicy_MarksTheNewPassword()
    {
        Api.On("POST api/auth/password", () => FakeApi.Problem(HttpStatusCode.BadRequest, "validation.failed", """{"newPassword":["x"]}"""));

        var page = Fill("eskiparola1", "yeniparola2");

        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("#newPassword-error").TextContent));
    }
}
