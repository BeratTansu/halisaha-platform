using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Dilim 36a: Özet, saha tablosu, kapatma onayı ve saha formu.</summary>
public sealed class AdminPanelPageTests : PageTestContext
{
    public AdminPanelPageTests()
    {
        SignInAsAdmin();
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":3401,"name":"Kadıköy"}]""");
    }

    private static string OverviewJson(int reports = 0, int closedMatches = 0, int venues = 4, string districts = "[]") => $$"""
        {"attention":{"openReports":{{reports}},"oldestOpenReportAt":{{(reports > 0 ? "\"2026-12-02T10:00:00+00:00\"" : "null")}},"matchesAtClosedVenues":{{closedMatches}}},
         "members":{"active":1240,"newLast7Days":6,"suspended":1},"matches":{"upcoming":14,"openSpots":37},"venues":{"active":{{venues}},"closed":2},
         "weeks":[{"startsOn":"2026-11-23","matches":2,"newMembers":0},{"startsOn":"2026-11-30","matches":4,"newMembers":0}],
         "busyVenues":[],"districtsWithoutVenue":{{districts}}}
        """;

    private static string VenueJson(int id, string name = "Arena", bool active = true, int upcoming = 0, int weekly = 0) => $$"""
        {"id":{{id}},"name":"{{name}}","address":"Moda Cd. 1","latitude":40.98,"longitude":29.03,"isActive":{{(active ? "true" : "false")}},
         "district":{"id":3401,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},"upcomingMatches":{{upcoming}},"weeklySeries":{{weekly}},"totalMatches":9}
        """;

    private static string ListJson(string items, int total = 1, int page = 1) =>
        $$"""{"items":[{{items}}],"page":{{page}},"pageSize":25,"total":{{total}},"activeCount":{{total}},"closedCount":0}""";

    // ---- Özet ----

    [Fact]
    public void Overview_PutsTheWorkFirst_AndShowsTheTotals()
    {
        Api.On("GET api/admin/overview", HttpStatusCode.OK, OverviewJson(reports: 3, closedMatches: 2));

        var page = Open<AdminOverview>("/admin");

        page.WaitForElement("[data-attention]");
        Assert.Equal(["reports", "closed-venues"], page.FindAll("[data-attention]").Select(a => a.GetAttribute("data-attention")));
        Assert.Equal("/admin/venues?status=Closed&sort=UpcomingMatches", page.Find("[data-attention=closed-venues]").GetAttribute("href"));
        Assert.Contains("En eskisi: 2 gün", page.Find("[data-attention=reports]").TextContent, StringComparison.Ordinal);
        Assert.Equal("1.240", page.Find("[data-tile=members] dd").TextContent);
        Assert.Equal(["60px", "120px"], page.FindAll("[data-chart=matches] .bar").Select(b => b.GetAttribute("style")!.Replace("height:", "")));
        Assert.Contains("Son sekiz haftada kayıt yok.", page.Find("[data-chart=members]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Overview_WithNothingWaiting_SaysSo()
    {
        Api.On("GET api/admin/overview", HttpStatusCode.OK, OverviewJson());

        Assert.Equal("Bekleyen iş yok.", Open<AdminOverview>("/admin").WaitForElement("[data-attention=none]").TextContent);
    }

    [Fact]
    public void Overview_WithoutAnyVenue_LeadsToAddingOne_AndDistrictsPrefillTheForm()
    {
        Api.On("GET api/admin/overview", HttpStatusCode.OK, OverviewJson(venues: 0,
            districts: """[{"districtId":3401,"districtName":"Kadıköy","provinceId":34,"provinceName":"İstanbul","members":9}]"""));

        var page = Open<AdminOverview>("/admin");

        Assert.Equal("/admin/venues/new", page.WaitForElement("[data-attention=no-venue]").GetAttribute("href"));
        Assert.Empty(page.FindAll("[data-attention=none]"));
        Assert.Equal("/admin/venues/new?provinceId=34&districtId=3401", page.Find("[data-missing] a").GetAttribute("href"));
    }

    // ---- Sahalar ----

    [Fact]
    public void Venues_FiltersLiveInTheAddress_AndGoToTheApi()
    {
        Api.On("GET api/admin/venues", HttpStatusCode.OK, ListJson(VenueJson(7), total: 60, page: 2));
        var page = Open<AdminVenues>("/admin/venues?status=Active&page=2");
        page.WaitForElement("[data-venue='7']");
        Assert.Equal("/api/admin/venues?status=Active&page=2", Api.Urls.Last(u => u.StartsWith("/api/admin/venues", StringComparison.Ordinal)));
        Assert.Equal("26–26 / 60", page.Find("[data-range]").TextContent);

        page.Find("#venue-search").Input("moda ");

        page.WaitForAssertion(() => Assert.Equal("/admin/venues?status=Active&search=moda", CurrentPath)); // süzgeç değişince ilk sayfa
        page.WaitForAssertion(() => Assert.Equal("/api/admin/venues?status=Active&search=moda",
            Api.Urls.Last(u => u.StartsWith("/api/admin/venues", StringComparison.Ordinal))));
        Assert.Equal("moda ", page.Find("#venue-search").GetAttribute("value")); // yazarken sondaki boşluk silinmez
    }

    [Fact]
    public void Venues_CloseAsksFirst_WithFreshNumbers()
    {
        Api.On("GET api/admin/venues", HttpStatusCode.OK, ListJson(VenueJson(7)));
        Api.On("GET api/admin/venues/7", HttpStatusCode.OK, VenueJson(7, upcoming: 3, weekly: 2)); // tablodan sonra değişmiş
        Api.On("POST api/venues/7/deactivate", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<AdminVenues>("/admin/venues");

        page.WaitForElement("[data-close]").Click();

        page.WaitForElement("[data-consequences]");
        Assert.Contains("3 maç iptal olmaz", page.Find("[data-upcoming]").TextContent, StringComparison.Ordinal);
        Assert.Contains("2 maçın yeni haftası açılmaz", page.Find("[data-weekly]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("POST api/venues/7/deactivate", Api.Routes);

        page.Find("[data-confirm-close]").Click();

        page.WaitForAssertion(() => Assert.Equal("Arena kapatıldı.", page.Find("[data-done]").TextContent));
        Assert.Contains("POST api/venues/7/deactivate", Api.Routes);
        Assert.Empty(page.FindAll(".sheet"));
    }

    [Fact]
    public void Venues_Empty_TellsAnEmptyListFromAnEmptyFilter()
    {
        Api.On("GET api/admin/venues", HttpStatusCode.OK, ListJson("", total: 0));

        Assert.Contains("Henüz saha yok.", Open<AdminVenues>("/admin/venues").WaitForElement(".empty-state").TextContent, StringComparison.Ordinal);
        Assert.Contains("Bu süzgeçle saha bulunamadı.", Open<AdminVenues>("/admin/venues?search=x").WaitForElement(".empty-state").TextContent, StringComparison.Ordinal);
    }

    // ---- Saha formu ----

    [Fact]
    public void NewVenue_WarnsAboutATwinOnce_ThenSaves()
    {
        Api.On("GET api/admin/venues", HttpStatusCode.OK, ListJson(VenueJson(6, "Arena Plus") + "," + VenueJson(7, "ARENA"), total: 2));
        Api.On("POST api/venues", HttpStatusCode.Created, """{"id":8}""");
        var page = OpenFilledForm();

        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Contains("ARENA", page.Find("[data-twin]").TextContent, StringComparison.Ordinal));
        Assert.DoesNotContain("POST api/venues", Api.Routes);

        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Equal("/admin/venues", CurrentPath));
        Assert.Equal("""{"name":"Arena","address":"Moda Cd. 1","latitude":40.98,"longitude":29.03,"districtId":3401,"phone":null,"cover":null,"teamSizes":[],"hasShower":null,"hasParking":null,"suggestionId":null}""",
            Api.Requests.Single(r => r.Route == "POST api/venues").Body);
    }

    [Fact]
    public void NewVenue_SaveAndAddAnother_KeepsTheDistrict()
    {
        Api.On("GET api/admin/venues", HttpStatusCode.OK, ListJson("", total: 0));
        Api.On("POST api/venues", HttpStatusCode.Created, """{"id":8}""");
        var page = OpenFilledForm();

        page.Find("[data-save-another]").Click();

        page.WaitForAssertion(() => Assert.Equal("Arena eklendi.", page.Find("[data-done]").TextContent));
        Assert.Equal("", page.Find("#name").GetAttribute("value") ?? "");
        Assert.Equal("3401", page.Find("#district").GetAttribute("value"));
    }

    [Fact]
    public void EditVenue_ServerRefusal_StaysOnTheForm_UnderTheField()
    {
        Api.On("GET api/admin/venues/7", HttpStatusCode.OK, VenueJson(7));
        Api.On("PUT api/venues/7", () => FakeApi.Problem(HttpStatusCode.BadRequest, "venue.outside_turkey"));
        Navigation.NavigateTo("/admin/venues/7");
        var page = Render<AdminVenueEdit>(p => p.Add(x => x.VenueId, 7));
        page.WaitForElement("#district option[value='3401']");
        Assert.Equal("40.98, 29.03", page.Find("#location").GetAttribute("value"));

        page.Find("#location").Input("29.03, 40.98");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("Türkiye'nin dışında", page.Find("#location-error").TextContent, StringComparison.Ordinal));
        Assert.Equal("29.03, 40.98", page.Find("#location").GetAttribute("value"));
    }

    private IRenderedComponent<AdminVenueEdit> OpenFilledForm()
    {
        var page = Open<AdminVenueEdit>("/admin/venues/new?provinceId=34&districtId=3401");
        page.WaitForElement("#district option[value='3401']");
        page.Find("#name").Change(" Arena ");
        page.Find("#address").Change("Moda Cd. 1");
        page.Find("#location").Input("40.98, 29.03");
        return page;
    }
}
