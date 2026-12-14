using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Dilim 27, Ara'nın üstü: "Müsaitim" kartı (V1 A), alt sayfa formu ve durum şeridi (V3 A). Saat 4 Aralık 2026 cuma 15:00 (Türkiye).
/// Mert'in profili: forvet, Kadıköy, İstanbul.
/// </summary>
public sealed class AvailabilityPanelTests : PageTestContext
{
    private const string Url = "api/me/availability";
    private const string Suggestions = "GET api/me/match-suggestions";

    private const string MeJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"mert@example.com","firstName":"Mert","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":439,"name":"Kadıköy"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"HS-7K3M-Q9TR"}}
        """;

    private const string WeeklyJson = """
        {"days":["2026-12-10","2026-12-05"],"slots":["Evening","Night"],"positions":["Goalkeeper"],
         "districts":[{"id":439,"name":"Kadıköy"},{"id":440,"name":"Üsküdar"}],"visibility":"Everyone","repeats":true,
         "expiresAt":"2026-12-18T12:00:00+00:00"}
        """;

    public AvailabilityPanelTests()
    {
        SignIn();
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("POST api/matches/search", HttpStatusCode.OK, """{"items":[],"page":1,"pageSize":20,"hasMore":false}""");
        Api.On(Suggestions, HttpStatusCode.OK, "[]");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK,
            """[{"id":439,"name":"Kadıköy"},{"id":440,"name":"Üsküdar"},{"id":441,"name":"Ataşehir"},{"id":442,"name":"Kartal"}]""");
    }

    private void NotAvailable() => Api.On($"GET {Url}", () => new HttpResponseMessage(HttpStatusCode.NoContent));

    private IRenderedComponent<Search> OpenSearch() => Open<Search>("/search");

    [Fact]
    public void WhenNotAvailable_TheCardOpensTheForm_WithHisDistrictAndPosition()
    {
        NotAvailable();
        var page = OpenSearch();

        page.WaitForElement("[data-availability-card]");
        page.Find("[data-open-availability]").Click();

        Assert.Equal(["Bugün", "Yarın", "Paz", "Pzt", "Sal", "Çar", "Per"], page.FindAll("[data-day]").Select(b => b.TextContent.Trim()));
        Assert.Equal(["439"], page.FindAll("[data-district]").Select(b => b.GetAttribute("data-district")));
        Assert.Equal(["Forward"], Pressed(page, "data-position"));
        Assert.Empty(Pressed(page, "data-day"));
        Assert.True(page.Find("[data-submit-availability]").HasAttribute("disabled")); // gün ve saat seçilmedi
    }

    [Fact]
    public void Submitting_SendsTheChoice_ThenShowsTheStrip_AndReloadsTheSuggestions()
    {
        NotAvailable();
        Api.On($"PUT {Url}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenSearch();
        page.WaitForElement("[data-open-availability]").Click();

        page.Find("[data-day='2026-12-10']").Click(); // perşembe
        page.Find("[data-slot='Evening']").Click();
        page.Find("[data-position='Goalkeeper']").Click();
        page.Find("[data-position='Forward']").Click(); // bırak
        page.Find("[data-repeats]").Click();
        Api.On($"GET {Url}", HttpStatusCode.OK, WeeklyJson);
        page.Find("[data-submit-availability]").Click();

        page.WaitForElement("[data-availability-strip]");
        using var body = JsonDocument.Parse(Api.Requests.Last(r => r.Route == $"PUT {Url}").Body!);
        Assert.Equal(
            """{"days":["2026-12-10"],"slots":["Evening"],"positions":["Goalkeeper"],"districtIds":[439],"visibility":"Everyone","repeats":true}""",
            body.RootElement.GetRawText());
        Assert.Equal("Müsaitsin · kaleci", page.Find(".avail-strip-title").TextContent);
        Assert.Equal("Per, Cmt · akşam, gece · Kadıköy, Üsküdar · Her hafta, 14 gün kaldı", page.Find(".avail-strip-details").TextContent);
        Assert.Empty(page.FindAll(".sheet"));
        Assert.Equal(2, Api.Routes.Count(r => r == Suggestions));
    }

    [Fact]
    public void AnyIsExclusive_AndTheDistrictsStopAtThree()
    {
        NotAvailable();
        var page = OpenSearch();
        page.WaitForElement("[data-open-availability]").Click();

        page.Find("[data-slot='Evening']").Click();
        page.Find("[data-slot='Night']").Click();
        page.Find("[data-slot='Any']").Click();
        Assert.Equal(["Any"], Pressed(page, "data-slot"));
        page.Find("[data-slot='Day']").Click();
        Assert.Equal(["Day"], Pressed(page, "data-slot"));

        foreach (var id in new[] { "440", "441" })
        {
            page.Find("[data-add-district]").Click();
            page.WaitForElement("[data-district-select]").Change(id);
        }

        Assert.Equal(["439", "440", "441"], page.FindAll("[data-district]").Select(b => b.GetAttribute("data-district")));
        Assert.Empty(page.FindAll("[data-add-district]"));
        page.Find("[data-district='440']").Click(); // kaldır
        Assert.Single(page.FindAll("[data-add-district]"));
    }

    [Fact]
    public void AStaleChoice_ShowsWhatToCheck()
    {
        NotAvailable();
        Api.On($"PUT {Url}", () => FakeApi.Problem(HttpStatusCode.BadRequest, "validation.failed", """{"days":["x"]}"""));
        var page = OpenSearch();
        page.WaitForElement("[data-open-availability]").Click();
        page.Find("[data-day='2026-12-04']").Click();
        page.Find("[data-slot='Night']").Click();

        page.Find("[data-submit-availability]").Click();

        page.WaitForAssertion(() => Assert.Contains("geçmiş bir gün", page.Find(".sheet .form-error").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void TheStrip_ExtendsAWeeklyOne_AndNotAvailableClearsIt()
    {
        Api.On($"GET {Url}", HttpStatusCode.OK, WeeklyJson);
        Api.On($"POST {Url}/extend", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On($"DELETE {Url}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenSearch();

        page.WaitForElement("[data-extend-availability]").Click();
        page.WaitForAssertion(() => Assert.Contains($"POST {Url}/extend", Api.Routes));

        NotAvailable();
        page.Find("[data-clear-availability]").Click();

        page.WaitForElement("[data-availability-card]");
        Assert.Contains($"DELETE {Url}", Api.Routes);
    }

    [Fact]
    public void AOneOff_HasNoExtendButton_AndEditOpensTheFormFilled()
    {
        Api.On($"GET {Url}", HttpStatusCode.OK, WeeklyJson.Replace("\"repeats\":true", "\"repeats\":false", StringComparison.Ordinal));
        var page = OpenSearch();

        page.WaitForElement("[data-availability-strip]");
        Assert.Empty(page.FindAll("[data-extend-availability]"));
        page.Find("[data-edit-availability]").Click();

        Assert.Equal(["2026-12-05", "2026-12-10"], Pressed(page, "data-day").Order());
        Assert.Equal(["Evening", "Night"], Pressed(page, "data-slot").Order());
        Assert.Equal(["439", "440"], page.FindAll("[data-district]").Select(b => b.GetAttribute("data-district")));
        Assert.Equal("Kaydet", page.Find("[data-submit-availability]").TextContent.Trim());
    }

    [Fact]
    public void IfItCannotBeRead_NothingIsShown()
    {
        Api.On($"GET {Url}", () => FakeApi.Problem(HttpStatusCode.InternalServerError, "system.unexpected"));
        var page = OpenSearch();

        page.WaitForAssertion(() => Assert.Contains($"GET {Url}", Api.Routes));
        Assert.Empty(page.FindAll("[data-availability-card]"));
        Assert.Empty(page.FindAll("[data-availability-strip]"));
    }

    private static List<string> Pressed<T>(IRenderedComponent<T> page, string attribute)
        where T : Microsoft.AspNetCore.Components.IComponent =>
        [.. page.FindAll($"[{attribute}][aria-pressed='true']").Select(b => b.GetAttribute(attribute)!)];
}
