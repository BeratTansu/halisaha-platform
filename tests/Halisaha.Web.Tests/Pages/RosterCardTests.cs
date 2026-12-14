using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Dilim 26 Parti 2, kadro kartı (V3 B): Mert, Ahmet'in maçında. Ahmet'in adına dokununca kart açılır: ad, pozisyon, takım; "Arkadaş isteği
/// gönder", "Engelle ya da bildir". Kendi satırında ve +1'de kart yok; arkadaşsa "Profilini gör".
/// </summary>
public sealed class RosterCardTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");
    private static readonly Guid AhmetsSpot = Guid.Parse("9e3f4051-6c7d-4e8f-a091-2c3d4e5f6071");
    private static readonly Guid Ahmet = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly string Detail = $"GET api/matches/{MatchId}";
    private static readonly string Roster = $"GET api/matches/{MatchId}/roster";
    private static readonly string Card = $"api/matches/{MatchId}/participants/{AhmetsSpot}";

    public RosterCardTests()
    {
        SignIn();
        Api.On(Detail, HttpStatusCode.OK, $$$"""
            {"id":"{{{MatchId}}}","type":"Mixed","state":"Open","startsAt":"2026-12-04T17:00:00+00:00","capacity":4,"teamSize":2,
             "missingPlayers":1,"description":null,"organizer":{"displayName":"Ahmet Y."},
             "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1","latitude":40.98,"longitude":29.03,"isActive":true,
                      "district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"}},
             "viewer":{"relation":"Participant","requestId":null,"actions":[]}}
            """);
    }

    private static string RosterJson(string? friendId = null, bool sent = false)
    {
        var friend = friendId is null ? "null" : $"\"{friendId}\"";
        var pending = sent ? "true" : "false";
        return $$$"""
            {"players":[{"displayName":"Ahmet Y.","position":"Goalkeeper","isOrganizer":true,"isMe":false,
                         "participationId":"{{{AhmetsSpot}}}","friendId":{{{friend}}},"friendRequestSent":{{{pending}}}},
                        {"displayName":"Mert K.","position":"Forward","isOrganizer":false,"isMe":true,"participationId":null}],
             "externalPlayerCount":1,
             "lineup":{"hasOpponent":true,"teams":[
                {"team":"A","formation":"1-0-0","slots":[{"line":"Goalkeeper","player":0,"external":false}]},
                {"team":"B","formation":"1-0-0","slots":[{"line":"Goalkeeper","player":1,"external":false},{"line":"Defender","player":null,"external":true}]}]}}
            """;
    }

    private IRenderedComponent<MatchPage> OpenList()
    {
        Navigation.NavigateTo($"/matches/{MatchId}");
        var page = Render<MatchPage>(p => p.Add(m => m.MatchId, MatchId));
        page.WaitForElement("[data-view='list']").Click();
        return page;
    }

    [Fact]
    public void OnlyOtherMembersRows_OpenACard()
    {
        Api.On(Roster, HttpStatusCode.OK, RosterJson());
        var page = OpenList();

        Assert.Single(page.FindAll("[data-card]"));
        Assert.Equal("Ahmet Y.", page.Find($"[data-card='{AhmetsSpot}']").TextContent);
        Assert.Empty(page.FindAll("li.me [data-card]"));
        Assert.Empty(page.FindAll("li.guest [data-card]"));
    }

    [Fact]
    public void TheCard_ShowsNamePositionTeam_AndSendsARequestByTheSpot()
    {
        Api.On(Roster, HttpStatusCode.OK, RosterJson());
        Api.On($"POST {Card}/friend-request", HttpStatusCode.Created, """{"displayName":"Ahmet Y.","becameFriends":false}""");
        var page = OpenList();

        page.Find("[data-card]").Click();

        Assert.Equal("Ahmet Y.", page.Find("#card-title").TextContent);
        Assert.Equal("Kaleci · bu maçta A takımı", page.Find("[data-card-meta]").TextContent);
        page.Find("[data-card-request]").Click();

        page.WaitForAssertion(() => Assert.Equal("Ahmet Y. adlı oyuncuya istek gönderildi.", page.Find("[data-card-done]").TextContent));
        Assert.True(page.Find("[data-card-requested]").HasAttribute("disabled"));
        Assert.Contains($"POST {Card}/friend-request", Api.Routes);
    }

    [Fact]
    public void APendingRequest_ShowsAsSent_AFriend_ShowsTheProfileLink()
    {
        Api.On(Roster, HttpStatusCode.OK, RosterJson(sent: true));
        var page = OpenList();
        page.Find("[data-card]").Click();
        Assert.Equal("İstek gönderildi", page.Find("[data-card-requested]").TextContent);
        page.Find(".roster-card .link-button").Click();

        Api.On(Roster, HttpStatusCode.OK, RosterJson(friendId: Ahmet.ToString()));
        page = OpenList();
        page.Find("[data-card]").Click();

        Assert.Equal($"/friends/{Ahmet}", page.Find("[data-card-profile]").GetAttribute("href"));
        Assert.Empty(page.FindAll("[data-card-request]"));
    }

    [Fact]
    public void ABlockedRequest_SaysOnlyCannotBeSent()
    {
        Api.On(Roster, HttpStatusCode.OK, RosterJson());
        Api.On($"POST {Card}/friend-request", () => FakeApi.Problem(HttpStatusCode.Conflict, "friend.request_unavailable"));
        var page = OpenList();

        page.Find("[data-card]").Click();
        page.Find("[data-card-request]").Click();

        page.WaitForAssertion(() => Assert.Equal("Şu an bu oyuncuya istek gönderilemiyor.", page.Find(".roster-card [role=alert]").TextContent));
    }

    [Fact]
    public void BlockOrReport_GoesThroughTheSpot()
    {
        Api.On(Roster, HttpStatusCode.OK, RosterJson());
        Api.On($"POST {Card}/report", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenList();

        page.Find("[data-card]").Click();
        page.Find("[data-card-block]").Click();
        page.Find("[data-choice='report']").Click();
        page.Find("[data-continue]").Click();
        page.Find("[data-reason='NoShow']").Change("NoShow");
        page.Find("[data-send-report]").Click();

        page.WaitForAssertion(() => Assert.Contains($"POST {Card}/report", Api.Routes));
        Assert.Equal("""{"reason":"NoShow","note":null}""", Api.Requests.Single(r => r.Route == $"POST {Card}/report").Body);
        page.WaitForAssertion(() => Assert.Contains("Ahmet Y. bildirildi ve engellendi.", page.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("POST api/reports", Api.Routes); // Id'li eski yol değil
    }

    [Fact]
    public void JustBlock_AlsoGoesThroughTheSpot()
    {
        Api.On(Roster, HttpStatusCode.OK, RosterJson());
        Api.On($"POST {Card}/block", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenList();

        page.Find("[data-card]").Click();
        page.Find("[data-card-block]").Click();
        page.Find("[data-choice='block']").Click();
        page.Find("[data-continue]").Click();

        page.WaitForAssertion(() => Assert.Contains($"POST {Card}/block", Api.Routes));
        Assert.DoesNotContain("POST api/me/blocks", Api.Routes);
    }
}
