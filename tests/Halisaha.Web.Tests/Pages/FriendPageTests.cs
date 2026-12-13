using System.Net;
using Bunit;
using Halisaha.Web.Pages;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Arkadaşın profili (Dilim 26, V2 A, A6, B5, V4 B): seviye tam sayı ya da "Henüz belli değil"; gizli profil yalnızca ad; "Maçıma
/// davet et" yalnızca açık, kendi maçlarını gösterir ve Id ile davet eder; "Engelle ya da bildir" iki adım.
/// </summary>
public sealed class FriendPageTests : PageTestContext
{
    private static readonly Guid Mert = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid MyOpenMatch = Guid.Parse("55555555-5555-4555-8555-555555555555");
    private static readonly string Profile = $"GET api/me/friends/{Mert}";

    public FriendPageTests()
    {
        SignIn();
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":0,"friendRequests":0}""");
    }

    private IRenderedComponent<FriendPage> OpenFriend()
    {
        Navigation.NavigateTo($"/friends/{Mert}");
        return Render<FriendPage>(p => p.Add(x => x.FriendId, Mert));
    }

    private void MertIs(bool hidden = false, string level = "4") =>
        Api.On(Profile, HttpStatusCode.OK, hidden
            ? $$"""{"userId":"{{Mert}}","displayName":"Mert K.","since":"2026-11-03T18:00:00+00:00","hidden":true,"position":null,"secondaryPosition":null,"side":null,"matches":null,"mvps":null,"level":null}"""
            : $$"""{"userId":"{{Mert}}","displayName":"Mert K.","since":"2026-11-03T18:00:00+00:00","hidden":false,"position":"Forward","secondaryPosition":"Midfielder","side":"Right","matches":23,"mvps":3,"level":{{level}}}""");

    [Fact]
    public void AVisibleProfile_ShowsLevelCountsAndLines()
    {
        MertIs();

        var page = OpenFriend();

        page.WaitForAssertion(() => Assert.Equal("Mert K.", page.Find("h1").TextContent));
        Assert.Equal("4 / 5", page.Find("[data-level] .stat-value").TextContent);
        Assert.Contains("23", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Orta saha", page.Find("dl").TextContent);
        Assert.Contains("Sağ", page.Find("dl").TextContent);
        Assert.Contains("3 Kasım'dan beri", page.Find(".friend-head").TextContent);
    }

    [Fact]
    public void BeforeThreeRatings_TheLevelIsNotKnownYet()
    {
        MertIs(level: "null");

        var page = OpenFriend();

        page.WaitForAssertion(() => Assert.Equal("Henüz belli değil", page.Find("[data-level] .stat-value").TextContent));
    }

    [Fact]
    public void AHiddenProfile_ShowsOnlyTheName()
    {
        MertIs(hidden: true);

        var page = OpenFriend();

        page.WaitForAssertion(() => Assert.Equal("Bu profil gizli.", page.Find("[data-hidden-profile] p").TextContent));
        Assert.Empty(page.FindAll(".stat-tiles"));
    }

    [Fact]
    public void InvitingToMyMatch_ListsOnlyMyOpenMatches_AndInvitesById()
    {
        MertIs();
        Api.On("GET api/me/matches", HttpStatusCode.OK, $$"""
            {"items":[
              {"kind":"Organizer","match":{"id":"{{MyOpenMatch}}","startsAt":"2026-12-05T17:00:00+00:00","venueName":"Moda Halısaha","districtName":"Kadıköy","organizer":"Ahmet Y.","state":"Open","missingPlayers":2},"myAttendance":null,"pendingApplications":0},
              {"kind":"Organizer","match":{"id":"{{Guid.NewGuid()}}","startsAt":"2026-12-06T17:00:00+00:00","venueName":"Dolu Saha","districtName":"Kadıköy","organizer":"Ahmet Y.","state":"Full","missingPlayers":0},"myAttendance":null,"pendingApplications":0},
              {"kind":"Player","match":{"id":"{{Guid.NewGuid()}}","startsAt":"2026-12-07T17:00:00+00:00","venueName":"Başkasının","districtName":"Kadıköy","organizer":"Can T.","state":"Open","missingPlayers":3},"myAttendance":null,"pendingApplications":0}
            ],"page":1,"pageSize":20,"hasMore":false}
            """);
        Api.On($"POST api/matches/{MyOpenMatch}/invitations", HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        var page = OpenFriend();

        page.WaitForElement("[data-invite-to-match]").Click();
        page.WaitForElement($"[data-pick-match='{MyOpenMatch}']");
        Assert.Single(page.FindAll("[data-pick-match]"));
        page.Find($"[data-pick-match='{MyOpenMatch}']").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K. davet edildi.", page.Find(".notice").TextContent));
        Assert.Equal($$"""{"playerId":"{{Mert}}"}""", Api.Requests.Single(r => r.Route == $"POST api/matches/{MyOpenMatch}/invitations").Body);
    }

    [Fact]
    public void Removing_AsksFirst_ThenGoesBackToTheList()
    {
        MertIs();
        Api.On($"DELETE api/me/friends/{Mert}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenFriend();

        page.WaitForElement("[data-remove-friend]").Click();
        Assert.DoesNotContain($"DELETE api/me/friends/{Mert}", Api.Routes);
        page.Find("[data-confirm-remove]").Click();

        page.WaitForAssertion(() => Assert.Equal("/friends?done=removed", CurrentPath));
    }

    [Fact]
    public void Reporting_IsTwoSteps_ReasonAndNote_ThenBack()
    {
        MertIs();
        Api.On("POST api/reports", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenFriend();

        page.WaitForElement("[data-block-or-report]").Click();
        Assert.True(page.Find("[data-continue]").HasAttribute("disabled"));
        page.Find("[data-choice='report']").Click();
        page.Find("[data-continue]").Click();
        page.Find("[data-reason='NoShow']").Change(true);
        page.Find("#report-note").Input("Uc mactir gelmedi.");
        page.Find("[data-send-report]").Click();

        page.WaitForAssertion(() => Assert.Equal("/friends?done=reported", CurrentPath));
        Assert.Equal($$"""{"userId":"{{Mert}}","reason":"NoShow","note":"Uc mactir gelmedi."}""", Api.Requests.Single(r => r.Route == "POST api/reports").Body);
    }

    [Fact]
    public void BlockingOnly_SendsABlock_WithoutAReport()
    {
        MertIs();
        Api.On("POST api/me/blocks", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenFriend();

        page.WaitForElement("[data-block-or-report]").Click();
        page.Find("[data-choice='block']").Click();
        page.Find("[data-continue]").Click();

        page.WaitForAssertion(() => Assert.Equal("/friends?done=blocked", CurrentPath));
        Assert.Equal($$"""{"userId":"{{Mert}}"}""", Api.Requests.Single(r => r.Route == "POST api/me/blocks").Body);
        Assert.DoesNotContain("POST api/reports", Api.Routes);
    }
}
