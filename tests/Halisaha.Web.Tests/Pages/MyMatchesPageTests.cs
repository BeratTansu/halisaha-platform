using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Maçlarım (Dilim 13, karar 3C): Yaklaşan'da üç bölüm (senin cevabın, organizatörün cevabı, gidiyorsun), Geçmiş'te
/// kendi yoklaman ve kaçırdığın davetler; boş, hata, daha fazla ve sekme adreste.
/// </summary>
public sealed class MyMatchesPageTests : PageTestContext
{
    private const string Upcoming = "GET api/me/matches";
    private const string Invitations = "GET api/me/invitations";
    private const string Applications = "GET api/me/applications";

    public MyMatchesPageTests()
    {
        SignIn();
        Api.On(Invitations, HttpStatusCode.OK, "[]");
        Api.On(Applications, HttpStatusCode.OK, "[]");
        Api.On(Upcoming, HttpStatusCode.OK, Page(hasMore: false));
    }

    [Fact]
    public void Upcoming_HasThreeSections_EachSayingWhoseMoveItIs()
    {
        Api.On(Invitations, HttpStatusCode.OK, $"[{{\"invitationId\":\"{Guid.NewGuid()}\",\"match\":{Match("Göztepe Park", "Open", day: 12)},\"invitedAt\":\"2026-12-04T10:00:00+00:00\"}}]");
        Api.On(Applications, HttpStatusCode.OK, $"[{{\"applicationId\":\"{Guid.NewGuid()}\",\"match\":{Match("Moda Spor Tesisi", "Open")},\"appliedAt\":\"2026-12-04T10:00:00+00:00\"}}]");
        Api.On(Upcoming, HttpStatusCode.OK, Page(false, Item("Organizer", Match("Arena Halısaha", "Open", missing: 3)), Item("Player", Match("Fenerbahçe Saha", "Full", day: 6))));

        var page = OpenAt("/me/matches");

        page.WaitForAssertion(() => Assert.Equal(4, page.FindAll(".match-row").Count));
        Assert.Equal(["Senin cevabını bekliyor", "Organizatörün cevabını bekliyorsun", "Gidiyorsun"], page.FindAll(".list-title").Select(h => h.TextContent));
        Assert.Equal(
            [
                "Ahmet Y. seni çağırdı · Göztepe Park|Cevap ver",
                "Başvurdun · Moda Spor Tesisi|Bekliyor",
                "Sen açtın · Arena Halısaha · 3 kişi eksik|Senin maçın",
                "Kadrodasın · Fenerbahçe Saha|",
            ],
            page.FindAll(".match-row").Select(Row));
        Assert.Equal("/matches/" + MatchIds["Göztepe Park"], page.Find(".match-row").GetAttribute("href"));
    }

    [Fact]
    public void MyMatchWithApplications_IsMyMove_AndGoesToTheManageScreen_ThenGoesBackWhenAnswered()
    {
        Api.On(Invitations, HttpStatusCode.OK, $"[{{\"invitationId\":\"{Guid.NewGuid()}\",\"match\":{Match("Göztepe Park", "Open", day: 12)},\"invitedAt\":\"2026-12-04T10:00:00+00:00\"}}]");
        Api.On(Upcoming, HttpStatusCode.OK, Page(false,
            Item("Organizer", Match("Arena Halısaha", "Open", missing: 3), pending: 2),
            Item("Organizer", Match("Kartal Halısaha", "Full", day: 8, missing: 0)),
            Item("Player", Match("Fenerbahçe Saha", "Open", day: 9), pending: 1))); // oyuncu satırında sayı olmaz; olsa da hamle onun değil

        var page = OpenAt("/me/matches");

        page.WaitForAssertion(() => Assert.Equal(4, page.FindAll(".match-row").Count));
        Assert.Equal(["Senin cevabını bekliyor", "Gidiyorsun"], page.FindAll(".list-title").Select(h => h.TextContent));
        Assert.Equal(
            [
                "Senin maçın · Arena Halısaha · 2 başvuru cevap bekliyor|Yönet",
                "Ahmet Y. seni çağırdı · Göztepe Park|Cevap ver",
                "Sen açtın · Kartal Halısaha · Dolu|Senin maçın",
                "Kadrodasın · Fenerbahçe Saha|",
            ],
            page.FindAll(".match-row").Select(Row));
        Assert.Equal($"/matches/{MatchIds["Arena Halısaha"]}/manage", page.Find(".match-row").GetAttribute("href"));
    }

    [Fact]
    public void ApplicationsAlone_OpenTheSection()
    {
        Api.On(Upcoming, HttpStatusCode.OK, Page(false, Item("Organizer", Match("Arena Halısaha", "Open"), pending: 1)));

        var page = OpenAt("/me/matches");

        page.WaitForAssertion(() => Assert.Equal(["Senin cevabını bekliyor"], page.FindAll(".list-title").Select(h => h.TextContent)));
    }

    [Fact]
    public void TheWeeklyQuestion_IsAskedInItsOwnWords()
    {
        Api.On(Invitations, HttpStatusCode.OK, $"[{{\"invitationId\":\"{Guid.NewGuid()}\",\"match\":{Match("Arena Halısaha", "Open")},\"invitedAt\":\"2026-12-04T10:00:00+00:00\",\"isWeekly\":true}}]");

        var page = OpenAt("/me/matches");

        page.WaitForAssertion(() => Assert.Equal("Ahmet Y. soruyor: bu hafta var mısın? · Arena Halısaha|Cevap ver", Row(page.Find(".match-row"))));
    }

    [Fact]
    public void ACancelledMatch_InTheWaitingLists_SaysSo()
    {
        Api.On(Applications, HttpStatusCode.OK, $"[{{\"applicationId\":\"{Guid.NewGuid()}\",\"match\":{Match("Moda Spor Tesisi", "Cancelled")},\"appliedAt\":\"2026-12-04T10:00:00+00:00\"}}]");

        var page = OpenAt("/me/matches");

        page.WaitForAssertion(() => Assert.Equal("Başvurdun · Moda Spor Tesisi|İptal edildi", Row(page.Find(".match-row"))));
        Assert.Contains("badge-red", page.Find(".match-row .badge").ClassList);
        Assert.Empty(page.FindAll(".empty-state")); // bekleyen bir şey varsa "yaklaşan maçın yok" denmez
    }

    [Fact]
    public void EmptySectionsAreNotShown_AndNothingAtAllOffersTheSearch()
    {
        var page = OpenAt("/me/matches");

        page.WaitForAssertion(() => Assert.Equal("Yaklaşan maçın yok.", page.Find(".empty-title").TextContent));
        Assert.Empty(page.FindAll(".list-title"));
        Assert.Equal("/search", page.Find(".empty-state a").GetAttribute("href"));
        Assert.Equal("/matches/new", page.Find(".page-head a.button").GetAttribute("href")); // Maç aç her zaman başta
    }

    [Fact]
    public void Past_ShowsMyOwnAttendance_AndMissedInvitations()
    {
        Api.On(Upcoming, HttpStatusCode.OK, Page(false,
            Item("Player", Match("Arena Halısaha", "Completed", day: 1), "Present"),
            Item("Player", Match("Moda Spor Tesisi", "Completed", day: 1), "Absent"),
            Item("Player", Match("Göztepe Park", "WithoutResult", day: 1), "NotRecorded"),
            Item("Organizer", Match("Fenerbahçe Saha", "Cancelled", day: 1), "NotRecorded"),
            Item("MissedInvitation", Match("Kalamış Saha", "Started", day: 1))));

        var page = OpenAt("/me/matches?when=past");

        page.WaitForAssertion(() => Assert.Equal(5, page.FindAll(".match-row").Count));
        Assert.Equal(
            [
                "Geldin · Arena Halısaha|Tamamlandı",
                "Gelmedin · Moda Spor Tesisi|Tamamlandı",
                "Yoklama girilmedi · Göztepe Park|Sonuçsuz",
                "Sen açtın · Fenerbahçe Saha|İptal edildi",
                "Davete cevap vermedin · Kalamış Saha|Başladı",
            ],
            page.FindAll(".match-row").Select(Row));
        Assert.Contains(Api.Requests, r => r.Route == Upcoming);
        Assert.DoesNotContain(Invitations, Api.Routes); // geçmişte cevap bekleyen yok
        Assert.Equal("Geçmiş", Pressed(page));
    }

    [Fact]
    public void TheTab_IsInTheAddress()
    {
        var page = OpenAt("/me/matches");
        page.WaitForElement(".empty-state");

        page.FindAll(".segment")[1].Click();

        Assert.Equal("/me/matches?when=past", CurrentPath);
    }

    [Fact]
    public void IfAnyListFails_TheWholeTabSaysTryAgain_NotHalfAList()
    {
        Api.On(Upcoming, HttpStatusCode.OK, Page(false, Item("Player", Match("Arena Halısaha", "Open"))));
        Api.On(Applications, () => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var page = OpenAt("/me/matches");

        page.WaitForElement(".error-box");
        Assert.Empty(page.FindAll(".match-row"));

        Api.On(Applications, HttpStatusCode.OK, "[]");
        page.Find(".error-box button").Click();
        page.WaitForAssertion(() => Assert.Single(page.FindAll(".match-row")));
    }

    [Fact]
    public void More_AppendsTheNextPage()
    {
        Api.On(Upcoming, HttpStatusCode.OK, Page(true, Item("Player", Match("Arena Halısaha", "Open"))));
        var page = OpenAt("/me/matches");
        page.WaitForElement(".match-row");

        Api.On(Upcoming, HttpStatusCode.OK, Page(false, Item("Player", Match("Moda Spor Tesisi", "Open"))));
        page.Find("button.wide").Click();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".match-row").Count));
        Assert.Equal("/api/me/matches?when=upcoming&page=2", Api.Urls.Last(u => u.StartsWith("/api/me/matches", StringComparison.Ordinal)));
        Assert.Empty(page.FindAll("button.wide"));
    }

    [Theory]
    [InlineData("/me/matches", "/api/me/matches?when=upcoming&page=1")]
    [InlineData("/me/matches?when=past", "/api/me/matches?when=past&page=1")]
    [InlineData("/me/matches?when=nonsense", "/api/me/matches?when=upcoming&page=1")] // bilinmeyen sekme: yaklaşan
    public void TheTabDecidesWhatIsAskedFor(string address, string asked)
    {
        var page = OpenAt(address);
        page.WaitForElement(".empty-state");

        Assert.Equal([asked], Api.Urls.Where(u => u.StartsWith("/api/me/matches", StringComparison.Ordinal)));
    }

    private readonly Dictionary<string, Guid> MatchIds = [];

    private IRenderedComponent<MyMatches> OpenAt(string url) => Open<MyMatches>(url);

    private static string Row(AngleSharp.Dom.IElement row) =>
        row.QuerySelector(".muted")!.TextContent + "|" + (row.QuerySelector(".badge")?.TextContent ?? "");

    private static string Pressed(IRenderedComponent<MyMatches> page) =>
        page.FindAll(".segment").Single(s => s.GetAttribute("aria-pressed") == "true").TextContent.Trim();

    private string Match(string venue, string state, int day = 4, int missing = 2)
    {
        var id = Guid.NewGuid();
        MatchIds[venue] = id;
        return $$$"""
            {"id":"{{{id}}}","startsAt":"2026-12-{{{day:00}}}T17:00:00+00:00","venueName":"{{{venue}}}","districtName":"Kadıköy",
             "organizer":"Ahmet Y.","state":"{{{state}}}","missingPlayers":{{{missing}}}}
            """;
    }

    private static string Item(string kind, string match, string? attendance = null, int pending = 0) =>
        $$$"""{"kind":"{{{kind}}}","match":{{{match}}},"myAttendance":{{{(attendance is null ? "null" : $"\"{attendance}\"")}}},"pendingApplications":{{{pending}}}}""";

    private static string Page(bool hasMore, params string[] items) =>
        $$$"""{"items":[{{{string.Join(",", items)}}}],"page":1,"pageSize":20,"hasMore":{{{(hasMore ? "true" : "false")}}}}""";
}
