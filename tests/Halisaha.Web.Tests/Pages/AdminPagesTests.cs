using System.Net;
using Bunit;
using Halisaha.Web.Layout;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Yönetici alanı (Dilim 26 Parti 2, 36a): dört bölümlü menü; oyuncu sayfasına girerse /admin'e gider; şikâyet kartından askıya alır,
/// Askılar'dan kaldırır.
/// </summary>
public sealed class AdminPagesTests : PageTestContext
{
    private static readonly Guid Mert = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly RenderFragment Page = b => b.AddMarkupContent(0, "<p id='page'>sayfa</p>");

    private static string ReportJson(Guid id, int open = 3, bool suspended = false) =>
        $$"""[{"id":"{{id}}","reporterName":"Emre Yılmaz","reportedId":"{{Mert}}","reportedName":"Mert Kaya","reason":"Harassment","note":"küfür","createdAt":"2026-12-04T10:00:00+00:00","reviewedAt":null,"reportedOpenReports":{{open}},"reportedSuspended":{{(suspended ? "true" : "false")}}}]""";

    [Fact]
    public void AdminLayout_HasItsOwnMenu_WithTheOpenReportCount()
    {
        SignInAsAdmin();
        Api.On("GET api/admin/reports/open-count", HttpStatusCode.OK, """{"count":12}""");
        Navigation.NavigateTo("/admin");

        var layout = Render<AdminLayout>(p => p.Add(x => x.Body, Page));

        Assert.NotNull(layout.Find("#page"));
        layout.WaitForAssertion(() => Assert.Equal("9+", layout.Find(".nav-count").TextContent));
        // Metin birebir: Razor'da "Şikâyetler@if" bitişik yazılırsa kod ekrana düz yazı olarak çıkar.
        Assert.Equal(["Özet", "Sahalar", "Üyeler", "Şikâyetler9+", "Maçlar", "Askılar", "İşlem kaydı"],
            layout.FindAll(".admin-nav a").Select(a => string.Join(' ', a.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
        Assert.Equal(["/admin", "/admin/venues", "/admin/members", "/admin/reports", "/admin/matches", "/admin/suspensions", "/admin/actions"],
            layout.FindAll(".admin-nav a").Select(a => a.GetAttribute("href")));
        Assert.Equal("Şikâyetler, 12 açık", layout.Find(".admin-nav a[href='/admin/reports']").GetAttribute("aria-label"));
        Assert.Empty(layout.FindAll(".tabs")); // oyuncu sekmeleri yok
        Assert.Equal("/admin", CurrentPath);
    }

    [Fact]
    public void AdminLayout_SendsAPlayerToSearch_AndNoOneToLogin()
    {
        SignIn();
        Navigation.NavigateTo("/admin");

        var layout = Render<AdminLayout>(p => p.Add(x => x.Body, Page));

        Assert.Equal("/search", CurrentPath);
        Assert.Empty(layout.FindAll("#page"));
    }

    [Fact]
    public void AdminLayout_SignedOut_GoesToLogin()
    {
        Navigation.NavigateTo("/admin/suspensions");

        Render<AdminLayout>(p => p.Add(x => x.Body, Page));

        Assert.Equal("/login?returnUrl=%2Fadmin%2Fsuspensions", CurrentPath);
    }

    [Fact]
    public void AppLayout_SendsAnAdminToAdmin_ButLetsHimChangeHisPassword()
    {
        SignInAsAdmin();
        Navigation.NavigateTo("/me");
        Render<AppLayout>(p => p.Add(x => x.Body, Page));
        Assert.Equal("/admin", CurrentPath);

        Navigation.NavigateTo("/me/password");
        var layout = Render<AppLayout>(p => p.Add(x => x.Body, Page));

        Assert.Equal("/me/password", CurrentPath);
        Assert.NotNull(layout.Find("#page"));
        Assert.Empty(layout.FindAll(".tabs a")); // oyuncu sekmeleri yok
        Assert.DoesNotContain("GET api/me/notifications/unread-count", Api.Routes); // oyuncu rozeti sorulmaz
    }

    [Fact]
    public void ReportCard_ShowsTheOpenCount_AndSuspends_AfterAPreviewAndANote()
    {
        SignInAsAdmin();
        var reportId = Guid.NewGuid();
        Api.On("GET api/admin/reports", HttpStatusCode.OK, ReportJson(reportId));
        Api.On($"GET api/admin/users/{Mert}/suspension-preview", HttpStatusCode.OK,
            $$"""{"userId":"{{Mert}}","fullName":"Mert Kaya","openReports":3,"matchesToCancel":1,"matchesToLeave":2}""");
        Api.On($"POST api/admin/users/{Mert}/suspension", HttpStatusCode.OK, """{"cancelledMatches":1,"leftMatches":2,"reviewedReports":3}""");
        var page = Open<AdminReports>("/admin/reports");

        page.WaitForElement($"[data-report='{reportId}'] [data-open-count]");
        Assert.Equal("3 açık şikâyet", page.Find("[data-open-count]").TextContent);
        page.Find("[data-suspend]").Click();

        page.WaitForElement("[data-consequences]");
        Assert.Equal("Mert Kaya askıya alınsın mı?", page.Find("#suspend-title").TextContent);
        Assert.Contains("1 yaklaşan maç iptal edilir", page.Find("[data-cancel]").TextContent, StringComparison.Ordinal);
        Assert.Contains("2 yaklaşan maçtan çıkar", page.Find("[data-leave]").TextContent, StringComparison.Ordinal);
        Assert.True(page.Find("[data-confirm-suspend]").HasAttribute("disabled")); // not zorunlu

        page.Find("#suspend-note").Input("3 kisiden taciz");
        page.Find("[data-confirm-suspend]").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert Kaya askıya alındı. 1 maç iptal edildi, 2 maçtan çıktı.", page.Find("[data-done]").TextContent));
        Assert.Contains("""{"note":"3 kisiden taciz"}""", Api.Requests.Single(r => r.Route == $"POST api/admin/users/{Mert}/suspension").Body, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".sheet"));
    }

    [Fact]
    public void ReportCard_OfASuspendedPlayer_SaysSo_AndHasNoSuspendButton()
    {
        SignInAsAdmin();
        var reportId = Guid.NewGuid();
        Api.On("GET api/admin/reports", HttpStatusCode.OK, ReportJson(reportId, open: 0, suspended: true));
        var page = Open<AdminReports>("/admin/reports");

        page.WaitForElement("[data-suspended]");
        Assert.Equal("Askıda", page.Find("[data-suspended]").TextContent);
        Assert.Empty(page.FindAll("[data-suspend]"));
    }

    [Fact]
    public void SuspendSheet_WhenAlreadySuspended_SaysSoInTurkish()
    {
        SignInAsAdmin();
        var reportId = Guid.NewGuid();
        Api.On("GET api/admin/reports", HttpStatusCode.OK, ReportJson(reportId));
        Api.On($"GET api/admin/users/{Mert}/suspension-preview", () => FakeApi.Problem(HttpStatusCode.Conflict, "suspension.already_active"));
        var page = Open<AdminReports>("/admin/reports");

        page.WaitForElement("[data-suspend]").Click();

        page.WaitForAssertion(() => Assert.Equal("Bu hesap zaten askıda.", page.Find(".sheet [role=alert]").TextContent));
        Assert.Empty(page.FindAll("[data-confirm-suspend]"));
    }

    [Fact]
    public void Suspensions_ListThem_AndLiftAfterConfirming()
    {
        SignInAsAdmin();
        var listed = $$"""[{"userId":"{{Mert}}","fullName":"Mert Kaya","suspendedAt":"2026-12-04T09:00:00+00:00","suspendedByName":"Ada Admin","note":"küfür","reportCount":3}]""";
        Api.On("GET api/admin/suspensions", HttpStatusCode.OK, listed);
        Api.On($"DELETE api/admin/users/{Mert}/suspension", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<AdminSuspensions>("/admin/suspensions");

        page.WaitForElement($"[data-suspension='{Mert}']");
        Assert.Contains("Askıya alan: Ada Admin · 3 şikâyet", page.Markup, StringComparison.Ordinal);
        page.Find("[data-lift]").Click();
        Assert.DoesNotContain($"DELETE api/admin/users/{Mert}/suspension", Api.Routes); // önce onay

        Api.On("GET api/admin/suspensions", HttpStatusCode.OK, "[]");
        page.Find("[data-confirm-lift]").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert Kaya için askı kaldırıldı.", page.Find("[data-done]").TextContent));
        Assert.Contains($"DELETE api/admin/users/{Mert}/suspension", Api.Routes);
        page.WaitForAssertion(() => Assert.Contains("Askıda kimse yok.", page.Markup, StringComparison.Ordinal));
    }
}
