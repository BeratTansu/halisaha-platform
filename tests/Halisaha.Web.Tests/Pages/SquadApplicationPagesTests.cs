using System.Net;
using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>"Takım bul" ve "Topçu arıyoruz" (Karar 42, Paket 3). Saat: Cuma 4 Aralık 2026, 15:00 İstanbul.</summary>
public sealed class SquadApplicationPagesTests : PageTestContext
{
    private const string Yurt = "11111111-1111-4111-8111-111111111111";
    private const string Kampus = "22222222-2222-4222-8222-222222222222";
    private const string Eski = "33333333-3333-4333-8333-333333333333";
    private const string Application = "a0000000-0000-4000-8000-000000000001";
    private const string Volkan = "a0000000-0000-4000-8000-000000000002";

    public SquadApplicationPagesTests() => SignIn();

    private static HttpResponseMessage NoContent() => new(HttpStatusCode.NoContent);

    private static string Team(string id, string name, string positions, string rest = "\"playedRecently\":false,\"applicationId\":null,\"canApply\":true") => $$"""
        {"squad":{"id":"{{id}}","name":"{{name}}","color":"White"},"districtName":"Kadıköy","memberCount":14,"captainName":"Ahmet Y.","tempo":"Competitive","positions":[{{positions}}],"isMine":false,{{rest}}}
        """;

    private IRenderedComponent<SquadSearch> Search(params string[] teams)
    {
        Api.On("GET api/squads/seeking", HttpStatusCode.OK, $"[{string.Join(',', teams)}]");
        return Open<SquadSearch>("/search/teams?district=439");
    }

    [Fact]
    public void TheList_ShowsWhoIsWanted_AndAPositionFilters_ButNotTheTeamsIKnow()
    {
        var page = Search(
            Team(Eski, "Eski Dostlar", "", "\"playedRecently\":true,\"applicationId\":null,\"canApply\":true"),
            Team(Yurt, "Yurt Spor", "\"Goalkeeper\""), Team(Kampus, "Kampüs Yıldız", "\"Defender\",\"Forward\""));

        page.WaitForAssertion(() => Assert.Equal("2 takım topçu arıyor", page.Find("[data-count]").TextContent));
        Assert.Equal(["Birlikte oynadınız", "Kaleci arıyor", "Defans, forvet"], page.FindAll("[data-wants]").Select(w => w.TextContent));
        Assert.Contains("14 üye, Ahmet Y.", page.Find($"[data-team='{Yurt}']").TextContent);

        page.Find("[data-position='Forward']").Click();
        Assert.Equal([Eski, Kampus], page.FindAll("[data-team]").Select(t => t.GetAttribute("data-team")));
        Assert.Equal("/teams/new", page.Find(".own-team a").GetAttribute("href"));
        Assert.Equal("Takım bul", page.Find(".find-tab[aria-current]").TextContent);
    }

    [Fact]
    public void Applying_AndTakingItBack()
    {
        var page = Search(Team(Yurt, "Yurt Spor", "\"Any\""));
        Api.On($"POST api/squads/{Yurt}/applications", HttpStatusCode.Created, $$"""{"id":"{{Application}}","joined":false}""");
        Api.On($"DELETE api/me/squad-applications/{Application}", NoContent);
        page.WaitForElement("[data-apply]");
        Api.On("GET api/squads/seeking", HttpStatusCode.OK,
            $"[{Team(Yurt, "Yurt Spor", "\"Any\"", $"\"playedRecently\":false,\"applicationId\":\"{Application}\",\"canApply\":false")}]");
        page.Find("[data-apply]").Click();

        page.WaitForElement("[data-withdraw]").Click();
        page.WaitForAssertion(() => Assert.Contains("geri alındı", page.Find("[role=status]").TextContent));
    }

    [Fact]
    public void WhenTheTeamHadInvitedMe_ApplyingTakesMeToTheTeam()
    {
        var page = Search(Team(Yurt, "Yurt Spor", "\"Any\""));
        Api.On($"POST api/squads/{Yurt}/applications", HttpStatusCode.Created, """{"id":null,"joined":true}""");
        page.WaitForElement("[data-apply]").Click();

        page.WaitForAssertion(() => Assert.EndsWith($"/teams/{Yurt}", Navigation.Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void ARefusal_IsSaidPlainly_AndAWaitingPlayerSeesNoButton()
    {
        var page = Search(Team(Yurt, "Yurt Spor", "\"Any\""), Team(Kampus, "Kampüs Yıldız", "\"Any\"", "\"playedRecently\":false,\"applicationId\":null,\"canApply\":false"));
        Api.On($"POST api/squads/{Yurt}/applications", HttpStatusCode.Conflict, """{"status":409,"code":"squad.too_many_applications"}""");
        page.WaitForElement("[data-apply]");
        Assert.Contains("Şu an başvuramazsın", page.Find($"[data-team='{Kampus}']").TextContent);
        page.Find("[data-apply]").Click();

        page.WaitForAssertion(() => Assert.Contains("5 başvurun var", page.Find("[role=alert]").TextContent));
    }

    // ---- Topçu arıyoruz ----

    private static string Board(string positions = "", string until = "null", int free = 4) => $$"""
        {"squad":{"id":"{{Yurt}}","name":"Yurt Spor","color":"White"},"positions":[{{positions}}],"until":{{until}},"freeSpots":{{free}},
         "applications":[{"id":"{{Application}}","playerId":"{{Eski}}","displayName":"Emre V.","position":"Goalkeeper","jersey":null,"level":4,"playedWithUs":true,"sentAt":"2026-12-04T09:00:00+00:00"}],
         "guests":[{"playerId":"{{Volkan}}","displayName":"Volkan R.","position":"Defender","jersey":null,"level":null,"playedAt":"2026-12-01T18:00:00+00:00","isInvited":false}]}
        """;

    private IRenderedComponent<SquadApplicationsPage> OpenBoard(string board)
    {
        Api.On($"GET api/squads/{Yurt}/applications", HttpStatusCode.OK, board);
        Navigation.NavigateTo($"/teams/{Yurt}/applications");
        return Render<SquadApplicationsPage>(p => p.Add(x => x.SquadId, Guid.Parse(Yurt)));
    }

    [Fact]
    public void AnOpenAd_IsShownFirst_AndEditedInPlace()
    {
        Api.On($"PUT api/squads/{Yurt}/player-ad", NoContent);
        var page = OpenBoard(Board("\"Goalkeeper\"", "\"2027-01-03T12:00:00+00:00\""));

        page.WaitForAssertion(() => Assert.Contains("Kaleci arıyorsunuz", page.Find("[data-player-ad]").TextContent));
        Assert.Contains("İlanın son günü 3 Oca. Takımda 4 boş yer var.", page.Find("[data-player-ad]").TextContent);
        page.Find("[data-edit-ad]").Click();
        Assert.Equal("true", page.Find("[data-want='Goalkeeper']").GetAttribute("aria-pressed"));
        page.Find("[data-want='Goalkeeper']").Click();
        page.Find("[data-publish]").Click();
        Assert.Equal("En az bir mevki seç.", page.Find("[role=alert]").TextContent);

        page.Find("[data-want='Forward']").Click();
        page.Find("[data-want='Defender']").Click();
        page.Find("[data-publish]").Click();
        page.WaitForAssertion(() => Assert.Equal("""{"positions":["Defender","Forward"]}""", Api.Requests.Last(r => r.Route.StartsWith("PUT", StringComparison.Ordinal)).Body));
    }

    [Fact]
    public void AnApplicant_IsTakenIn_AndAGuestInvited()
    {
        Api.On($"POST api/squads/{Yurt}/applications/{Application}/accept", NoContent);
        Api.On($"POST api/squads/{Yurt}/invitations", HttpStatusCode.Created, """{"id":null,"joined":true}""");
        var page = OpenBoard(Board());

        var applicant = page.WaitForElement("[data-applicant]").TextContent;
        Assert.Contains("Kaleci, seviye 4", applicant);
        Assert.Contains("Sizinle oynadı", applicant);
        page.Find("[data-take]").Click();
        page.WaitForAssertion(() => Assert.Contains("Emre V. artık takımda.", page.Find("[role=status]").TextContent));
        Assert.DoesNotContain("seviye", page.Find("[data-guest]").TextContent);
        page.Find("[data-invite-guest]").Click();
        page.WaitForAssertion(() => Assert.Contains(Volkan, Api.Requests.Last(r => r.Route == $"POST api/squads/{Yurt}/invitations").Body));
    }

    [Fact]
    public void AFullTeam_CannotPublishAnAd()
    {
        var page = OpenBoard(Board(free: 0));
        page.WaitForElement("[data-full]");
        Assert.Empty(page.FindAll("[data-publish]"));
    }

    [Fact]
    public void TheHomePage_LeadsManagersToTheirApplications()
    {
        Api.On("GET api/me/home", HttpStatusCode.OK, $$"""
            {"next":null,"upcomingMatches":0,"questions":[],"rostersToChoose":[],"statsToApprove":[],"squadInvitations":[],"matchInvitations":[],
             "applications":[{"squad":{"id":"{{Yurt}}","name":"Yurt Spor","color":"White"},"count":2}]}
            """);
        var row = Open<HomeFeedPage>("/home").WaitForElement("[data-applications]");
        Assert.Contains("Takımına 2 başvuru var", row.TextContent);
        Assert.Equal($"/teams/{Yurt}/applications", row.GetAttribute("href"));
    }

    [Theory]
    [InlineData("2026-11-21T17:00:00+00:00", false, true)]
    [InlineData("2026-11-20T11:59:00+00:00", false, false)] // 14 gün doldu
    [InlineData("2026-11-21T17:00:00+00:00", true, false)] // zaten üye
    public void AfterTheMatch_AnOutsiderIsShownTheWayToTheTeam(string startsAt, bool member, bool shown)
    {
        Api.On($"GET api/matches/{Volkan}", HttpStatusCode.OK, $$"""
            {"id":"{{Volkan}}","type":"Mixed","state":"Completed","startsAt":"{{startsAt}}","capacity":14,"teamSize":7,"missingPlayers":0,"description":null,
             "organizer":{"displayName":"Ahmet Y."},
             "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd. 1","latitude":40.98,"longitude":29.03,"isActive":true,"district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"} },
             "viewer":{"relation":"Participant","requestId":null,"actions":[]},
             "squad":{"id":"{{Yurt}}","name":"Yurt Spor","color":"White","isAnnounced":true,"isListed":true,"isMember":{{(member ? "true" : "false")}},"canManage":false,"myAnswer":null,"coming":null,"waiting":null} }
            """);
        Navigation.NavigateTo($"/matches/{Volkan}");
        var page = Render<MatchPage>(p => p.Add(m => m.MatchId, Guid.Parse(Volkan)));

        page.WaitForElement(".match-main");
        Assert.Equal(shown ? 1 : 0, page.FindAll("[data-join-team]").Count);
    }

    [Theory]
    [InlineData("Any", "Her mevki", "Her mevkiye topçu arıyorsunuz")]
    [InlineData("Goalkeeper", "Kaleci arıyor", "Kaleci arıyorsunuz")]
    [InlineData("Goalkeeper,Midfielder", "Kaleci, orta saha", "Kaleci ve orta saha arıyorsunuz")]
    [InlineData("Goalkeeper,Defender,Forward", "Kaleci, defans, forvet", "Kaleci, defans ve forvet arıyorsunuz")]
    public void Positions_AreWrittenAsASentence(string positions, string card, string ad)
    {
        var chosen = positions.Split(',').Select(Enum.Parse<PositionChoice>).ToList();
        Assert.Equal((card, ad), (SquadText.Wanted(chosen), SquadText.Seeking(chosen)));
    }

    [Theory]
    [InlineData(NotificationType.SquadApplicationReceived, "Volkan R. Yurt Spor takımına girmek istiyor", $"/teams/{Yurt}/applications", "info")]
    [InlineData(NotificationType.SquadApplicationAccepted, "Yurt Spor takımına alındın", $"/teams/{Yurt}", "ok")]
    [InlineData(NotificationType.SquadApplicationRejected, "Yurt Spor başvurunu kabul etmedi", "/search/teams", "warn")]
    public void Notifications_SayWhatHappened_AndLeadThere(NotificationType type, string sentence, string href, string tone)
    {
        var notification = new Notification(
            Guid.NewGuid(), type, null, type == NotificationType.SquadApplicationRejected ? null : "Volkan R.", null, null, DateTimeOffset.UnixEpoch, false,
            SquadId: Guid.Parse(Yurt), SquadName: "Yurt Spor");
        Assert.Equal((sentence, href, tone), (NotificationText.Sentence(notification), NotificationText.Href(notification), NotificationText.Tone(type)));
    }
}
