using System.Net;
using Bunit;
using Halisaha.Web.Layout;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Dilim 36b ve 36c: üyeler, maçlar, işlem kaydı, saha önerileri ve saha formunun yeni alanları.</summary>
public sealed class AdminMembersAndMatchesPageTests : PageTestContext
{
    private const string Mert = "5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";
    private const string Arena = "7c3d4e5f-6a7b-4c8d-8e9f-1a2b3c4d5e6f";

    public AdminMembersAndMatchesPageTests()
    {
        SignInAsAdmin();
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":3401,"name":"Kadıköy"}]""");
    }

    private static string MemberJson(string suspendedAt = "null", int reports = 0) => $$"""
        {"userId":"{{Mert}}","fullName":"Mert Kaya","districtName":"Kadıköy","provinceName":"İstanbul","position":"Forward",
         "joinedAt":"2026-11-20T10:00:00+00:00","suspendedAt":{{suspendedAt}},"openReports":{{reports}},"playedMatches":1240,"organizedMatches":3}
        """;

    private static string DetailJson(string suspendedAt = "null", string suspensions = "[]") => $$"""
        {"member":{{MemberJson(suspendedAt, 1)}},"upcomingMatches":2,"absentMatches":1,
         "reports":[{"id":"{{Arena}}","reason":"NoShow","createdAt":"2026-12-01T10:00:00+00:00","reviewedAt":null}],"suspensions":{{suspensions}}}
        """;

    private static string MatchJson(string state = "Open") => $$"""
        {"id":"{{Arena}}","startsAt":"2026-12-05T17:00:00+00:00","type":"Mixed","state":"{{state}}","capacity":14,"filled":9,"venueId":7,"venueName":"Arena",
         "venueIsActive":false,"districtName":"Kadıköy","organizerId":"{{Mert}}","organizerName":"Mert Kaya","repeatsWeekly":true}
        """;

    [Fact]
    public void Members_ListWhoTheyAre_AndSearchGoesToTheAddress()
    {
        Api.On("GET api/admin/members", HttpStatusCode.OK,
            $$"""{"items":[{{MemberJson(reports: 2)}}],"page":1,"pageSize":25,"total":1,"activeCount":1,"suspendedCount":0}""");

        var page = Open<AdminMembers>("/admin/members?status=Active&page=2");

        var row = page.WaitForElement($"[data-member='{Mert}']");
        Assert.Equal($"/admin/members/{Mert}", row.QuerySelector("a")!.GetAttribute("href"));
        Assert.Contains("2 şikâyet", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("1.240", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("20 Kas 2026", row.TextContent, StringComparison.Ordinal);

        page.Find("#member-search").Input("mert ");
        page.WaitForAssertion(() => Assert.Equal("/admin/members?status=Active&search=mert", CurrentPath));
        Assert.Equal("mert ", page.Find("#member-search").GetAttribute("value"));
    }

    [Fact]
    public void Member_CanBeSuspended_AndTheHistoryIsShown()
    {
        Api.On($"GET api/admin/members/{Mert}", HttpStatusCode.OK, DetailJson());
        Api.On($"GET api/admin/users/{Mert}/suspension-preview", HttpStatusCode.OK,
            $$"""{"userId":"{{Mert}}","fullName":"Mert Kaya","openReports":1,"matchesToCancel":0,"matchesToLeave":0}""");
        Api.On($"POST api/admin/users/{Mert}/suspension", HttpStatusCode.OK, """{"cancelledMatches":0,"leftMatches":0,"reviewedReports":1}""");
        var page = Render<AdminMemberPage>(p => p.Add(x => x.UserId, Guid.Parse(Mert)));
        page.WaitForElement("[data-suspend]");
        Assert.Contains("Hiç askıya alınmadı.", page.Find("[data-suspensions]").TextContent, StringComparison.Ordinal);
        Assert.Equal($"/admin/matches?memberId={Mert}", page.Find("[data-matches]").GetAttribute("href"));

        page.Find("[data-suspend]").Click();
        page.WaitForElement("#suspend-note").Input("Üç kez gelmedi");
        Api.On($"GET api/admin/members/{Mert}", HttpStatusCode.OK, DetailJson("\"2026-12-04T12:00:00+00:00\"",
            """[{"suspendedAt":"2026-12-04T12:00:00+00:00","suspendedByName":"Berat A","note":"Üç kez gelmedi","liftedAt":null,"liftedByName":null}]"""));
        page.Find("[data-confirm-suspend]").Click();

        page.WaitForElement("[data-suspended]");
        Assert.Equal("Mert Kaya askıya alındı.", page.Find("[data-done]").TextContent);
        Assert.Contains("Sürüyor", page.Find("[data-suspensions]").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("[data-suspend]"));
        Assert.NotEmpty(page.FindAll("[data-lift]"));
    }

    [Fact]
    public void Matches_AreReadOnly_AndTheTabsCarryTheCounts()
    {
        Api.On("GET api/admin/matches", HttpStatusCode.OK,
            $$"""{"items":[{{MatchJson()}}],"page":1,"pageSize":25,"total":60,"upcomingCount":60,"pastCount":7,"cancelledCount":0}""");

        var page = Open<AdminMatches>($"/admin/matches?memberId={Mert}");

        var row = page.WaitForElement($"[data-match='{Arena}']");
        Assert.Contains("9 / 14", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("kapalı saha", row.TextContent, StringComparison.Ordinal);
        Assert.Empty(row.QuerySelectorAll("button"));
        Assert.Equal(["Yaklaşan (60)", "Geçmiş (7)", "İptal (0)"], page.FindAll("[data-when]").Select(b => b.TextContent));
        Assert.NotEmpty(page.FindAll("[data-only-member]"));

        page.Find("[data-next]").Click();
        Assert.Equal($"/admin/matches?memberId={Mert}&page=2", CurrentPath);
        page.Find("[data-when=Past]").Click(); // sekme değişince ilk sayfa
        Assert.Equal($"/admin/matches?memberId={Mert}&when=Past", CurrentPath);
    }

    [Fact]
    public void Match_ShowsTheRoster_AndEncodesWhatThePlayerWrote()
    {
        Api.On($"GET api/admin/matches/{Arena}", HttpStatusCode.OK, $$"""
            {"match":{{MatchJson("Completed")}},"description":"<b>kalın</b>","pricePerPlayer":150,"createdAt":"2026-12-01T10:00:00+00:00","cancelledAt":null,
             "completedAt":"2026-12-05T19:00:00+00:00","scoreA":5,"scoreB":3,"pendingRequests":0,
             "players":[{"userId":"{{Mert}}","fullName":"Mert Kaya","isOrganizer":true,"isDeleted":false,"attendance":"Present"},
                        {"userId":"{{Arena}}","fullName":"Silinmiş oyuncu","isOrganizer":false,"isDeleted":true,"attendance":"NotRecorded"}],"guests":["Eren E.",null]}
            """);

        var page = Render<AdminMatchPage>(p => p.Add(x => x.MatchId, Guid.Parse(Arena)));

        var roster = page.WaitForElement("[data-roster]");
        Assert.Equal($"/admin/members/{Mert}", Assert.Single(roster.QuerySelectorAll("a")).GetAttribute("href")); // silinen hesabın sayfası yok
        Assert.Contains("Eren E.", roster.TextContent, StringComparison.Ordinal);
        Assert.Contains("+1", roster.TextContent, StringComparison.Ordinal);
        Assert.Equal("<b>kalın</b>", page.Find("[data-description]").TextContent);
        Assert.Contains("5 – 3", page.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Actions_SayWhatWasDoneToWhat()
    {
        Api.On("GET api/admin/actions", HttpStatusCode.OK, $$"""
            {"items":[
              {"id":"{{Guid.NewGuid()}}","createdAt":"2026-12-04T11:00:00+00:00","type":"VenueUpdated","adminName":"Berat A","venueId":7,"venueName":"Arena","userId":null,"userName":null,"detail":"name,phone"},
              {"id":"{{Guid.NewGuid()}}","createdAt":"2026-12-04T10:00:00+00:00","type":"MemberSuspended","adminName":"Berat A","venueId":null,"venueName":null,"userId":"{{Mert}}","userName":"Mert Kaya","detail":null},
              {"id":"{{Guid.NewGuid()}}","createdAt":"2026-12-04T09:00:00+00:00","type":"SuggestionDeclined","adminName":"Berat A","venueId":null,"venueName":null,"userId":null,"userName":null,"detail":"Şaka Arena"}],
             "page":1,"pageSize":25,"total":3}
            """);

        var page = Open<AdminActions>("/admin/actions");

        page.WaitForElement("[data-action-type]");
        Assert.Contains("Değişen: ad, telefon", page.Find("[data-action-type=VenueUpdated]").TextContent, StringComparison.Ordinal);
        Assert.Equal($"/admin/members/{Mert}", page.Find("[data-action-type=MemberSuspended] a").GetAttribute("href"));
        Assert.Contains("Şaka Arena", page.Find("[data-action-type=SuggestionDeclined]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Suggestion_OpensTheVenueForm_AndTravelsWithTheVenue()
    {
        var suggestion = $$"""
            {"id":"{{Arena}}","name":"Moda Arena","district":{"id":3401,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},"note":"Köprünün altı",
             "status":"Pending","createdAt":"2026-12-04T10:00:00+00:00","decidedAt":null,"venueId":null,"suggestedById":"{{Mert}}","suggestedByName":"Mert Kaya"}
            """;
        Api.On("GET api/admin/venue-suggestions", HttpStatusCode.OK, $"[{suggestion}]");
        Api.On($"GET api/admin/venue-suggestions/{Arena}", HttpStatusCode.OK, suggestion);
        Api.On("GET api/admin/venues", HttpStatusCode.OK, """{"items":[],"page":1,"pageSize":100,"total":0,"activeCount":0,"closedCount":0}""");
        Api.On("POST api/venues", HttpStatusCode.Created, """{"id":8}""");
        var list = Open<AdminSuggestions>("/admin/venues/suggestions");
        var address = list.WaitForElement("[data-approve]").GetAttribute("href")!;

        var form = Open<AdminVenueEdit>(address);
        form.WaitForElement("[data-from-suggestion]");
        Assert.Equal("Moda Arena", form.Find("#name").GetAttribute("value"));
        form.Find("#address").Change("Moda Cd. 1");
        form.Find("#location").Input("40.98, 29.03");
        form.Find("#phone").Change("0216 555 12 34");
        form.Find("#cover").Change("Covered");
        form.Find("#shower").Change("yes");
        form.Find("#parking").Change("no");
        form.Find("[data-size='7']").Click();
        form.Find("form").Submit();

        form.WaitForAssertion(() => Assert.Equal("/admin/venues/suggestions", CurrentPath));
        var body = Api.Requests.Last(r => r.Route == "POST api/venues").Body!;
        Assert.Contains($"\"suggestionId\":\"{Arena}\"", body, StringComparison.Ordinal);
        Assert.Contains("\"phone\":\"0216 555 12 34\",\"cover\":\"Covered\",\"teamSizes\":[7],\"hasShower\":true,\"hasParking\":false", body, StringComparison.Ordinal);
    }

    [Fact]
    public void Suggestion_CanBeClosedWithAReason()
    {
        Api.On("GET api/admin/venue-suggestions", HttpStatusCode.OK, $$"""
            [{"id":"{{Arena}}","name":"Moda Arena","district":{"id":3401,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},"note":null,
              "status":"Pending","createdAt":"2026-12-04T10:00:00+00:00","decidedAt":null,"venueId":null,"suggestedById":null,"suggestedByName":null}]
            """);
        Api.On($"POST api/admin/venue-suggestions/{Arena}/decline", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<AdminSuggestions>("/admin/venues/suggestions");

        page.WaitForElement("[data-listed]").Click();

        page.WaitForAssertion(() => Assert.Contains("Zaten listede", page.Find("[data-done]").TextContent, StringComparison.Ordinal));
        Assert.Contains("AlreadyListed", Api.Requests.Last(r => r.Route.StartsWith("POST", StringComparison.Ordinal)).Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Menu_KeepsTheRestUnderMore_AndClosesItAfterNavigating()
    {
        Api.On("GET api/admin/reports/open-count", HttpStatusCode.OK, """{"count":0}""");
        Navigation.NavigateTo("/admin");
        var layout = Render<AdminLayout>(p => p.Add(x => x.Body, (RenderFragment)(b => b.AddContent(0, "sayfa"))));
        Assert.Equal(["/admin", "/admin/venues", "/admin/members", "/admin/reports", "/admin/matches", "/admin/suspensions", "/admin/actions"],
            layout.FindAll("nav a").Select(a => a.GetAttribute("href")));

        layout.Find("[data-more]").Click();
        Assert.Contains("open", layout.Find("#admin-more").ClassList);

        Navigation.NavigateTo("/admin/matches");
        layout.WaitForAssertion(() => Assert.DoesNotContain("open", layout.Find("#admin-more").ClassList));
        Assert.Contains("active", layout.Find("[data-more]").ClassList);
    }
}
