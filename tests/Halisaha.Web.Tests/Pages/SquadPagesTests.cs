using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Ana sayfa ve kalıcı takım ekranları (Karar 42). Saat: Cuma 4 Aralık 2026, 15:00 İstanbul.</summary>
public sealed class SquadPagesTests : PageTestContext
{
    private const string Squad = "11111111-1111-4111-8111-111111111111";
    private const string Match = "7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string Ahmet = "a0000000-0000-4000-8000-000000000001";
    private const string Mert = "a0000000-0000-4000-8000-000000000002";
    private const string Emre = "a0000000-0000-4000-8000-000000000003";
    private const string Can = "a0000000-0000-4000-8000-000000000004";
    private const string Badge = $$"""{"id":"{{Squad}}","name":"Kartallar","color":"Blue"}""";

    public SquadPagesTests() => SignIn();

    private static HttpResponseMessage NoContent() => new(HttpStatusCode.NoContent);

    private string BodyOf(string route) => Api.Requests.Last(r => r.Route == route).Body!;

    // ---- Ana sayfa ----

    private const string EmptyHome =
        """{"next":null,"upcomingMatches":0,"questions":[],"rostersToChoose":[],"statsToApprove":[],"squadInvitations":[],"matchInvitations":[]}""";

    private const string BusyHome = $$"""
        {"next":{"matchId":"{{Match}}","type":"WithOpponent","teamSize":7,"startsAt":"2026-12-04T17:00:00+00:00","venueName":"Moda Halısaha","districtName":"Kadıköy",
                 "squad":{{Badge}},"isOrganizer":false,"rosterCount":5,"capacity":7},"upcomingMatches":2,
         "questions":[{"matchId":"{{Match}}","squad":{{Badge}},"type":"WithOpponent","teamSize":7,"startsAt":"2026-12-05T17:00:00+00:00","venueName":"Moda Halısaha","districtName":"Kadıköy","coming":8}],
         "rostersToChoose":[{"matchId":"{{Match}}","squad":{{Badge}},"startsAt":"2026-12-05T17:00:00+00:00","coming":9,"waiting":2}],
         "statsToApprove":[{"matchId":"{{Match}}","startsAt":"2026-12-03T17:00:00+00:00","venueName":"Moda Halısaha","declarations":4}],
         "squadInvitations":[{"id":"{{Emre}}","squad":{"id":"{{Mert}}","name":"Yurt Spor","color":"Red"},"districtName":"Bucak","tempo":"Competitive","memberCount":14,"invitedBy":"Emre K.","expiresAt":"2027-01-01T00:00:00+00:00"}],
         "matchInvitations":[{"requestId":"{{Can}}","matchId":"{{Match}}","startsAt":"2026-12-06T17:00:00+00:00","venueName":"Moda Halısaha","districtName":"Kadıköy","organizerDisplayName":"Can D.","state":"Open","missingPlayers":2,"sentAt":"2026-12-04T10:00:00+00:00","isWeekly":true}]}
        """;

    [Fact]
    public void Home_ShowsTheNextMatch_AndEverythingWaitingForMe()
    {
        Api.On("GET api/me/home", HttpStatusCode.OK, BusyHome);
        Api.On("POST api/matches/search", HttpStatusCode.OK, """{"items":[],"page":1,"pageSize":20,"hasMore":false}""");

        var page = Open<HomeFeedPage>("/home");

        page.WaitForAssertion(() => Assert.Equal("Bugün 20:00", page.Find("h1").TextContent));
        Assert.Contains("Kartallar", page.Find(".band-text").TextContent);
        Assert.Contains("Kartallar, Moda Halısaha. 8 kişi varım dedi.", page.Find("[data-question]").TextContent);
        Assert.Equal($"/matches/{Match}/squad", page.Find("[data-choose]").GetAttribute("href"));
        Assert.Equal($"/matches/{Match}/manage", page.Find("[data-approve]").GetAttribute("href"));
        Assert.Contains("Bu hafta var mısın?", page.Find("[data-invited]").TextContent);
        Assert.Contains("Emre K. seni Yurt Spor takımına çağırıyor", page.Find("[data-squad-invitation]").TextContent);
        Assert.Contains("Bucak, 14 üye, Rekabetçi", page.Find("[data-squad-invitation]").TextContent);
        // "Bugün" sunucunun değil kullanıcının günü, bölge verilmez: profil ilçesi.
        Assert.Equal("""{"page":1,"day":"2026-12-04"}""", BodyOf("POST api/matches/search"));
    }

    [Fact]
    public void Home_AnsweringKeepsTheCard_AndSaysWhatHappensNext()
    {
        Api.On("GET api/me/home", HttpStatusCode.OK, BusyHome);
        Api.On($"PUT api/matches/{Match}/answer", NoContent);
        var page = Open<HomeFeedPage>("/home");

        page.WaitForElement("[data-question] [data-coming='yes']").Click();

        page.WaitForAssertion(() => Assert.Contains("Varım dedin. Kadroyu kaptan açıklar.", page.Find("[data-question]").TextContent));
        Assert.Equal("""{"coming":true}""", BodyOf($"PUT api/matches/{Match}/answer"));
        Assert.Equal("true", page.Find("[data-coming='yes']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Home_WithNothing_PointsToTheSearch()
    {
        Api.On("GET api/me/home", HttpStatusCode.OK, EmptyHome);

        var page = Open<HomeFeedPage>("/home");

        page.WaitForAssertion(() => Assert.Equal("Henüz maçın yok", page.Find("h1").TextContent));
        Assert.NotNull(page.Find("[data-nothing-waits]"));
        Assert.Equal("/search", page.Find(".band-primary").GetAttribute("href"));
    }

    // ---- Takımım ----

    private static string Mine(string role) =>
        $$"""{"squads":[{"id":"{{Squad}}","name":"Kartallar","color":"Blue","districtName":"Kadıköy","tempo":"Balanced","myRole":"{{role}}","memberCount":3,"unansweredMatches":0}],"invitations":[]}""";

    private static string Detail(string role) => $$"""
        {"id":"{{Squad}}","name":"Kartallar","color":"Blue","districtId":439,"districtName":"Kadıköy","provinceId":34,"tempo":"Balanced","myRole":"{{role}}","playedMatches":4,
         "members":[{"playerId":{{Id(role, Ahmet)}},"displayName":"Ahmet Y.","position":"Midfielder","jersey":null,"role":"Captain","isMe":{{(role == "Captain" ? "true" : "false")}},"isActive":true},
                    {"playerId":{{Id(role, Mert)}},"displayName":"Mert K.","position":"Forward","jersey":null,"role":"Player","isMe":{{(role == "Player" ? "true" : "false")}},"isActive":true}],
         "upcoming":[{"matchId":"{{Match}}","type":"WithOpponent","startsAt":"2026-12-05T17:00:00+00:00","capacity":7,"rosterCount":1,"venueName":"Moda Halısaha","districtName":"Kadıköy",
                      "myAnswer":null,"onRoster":false,"isOrganizer":false,"isAnnounced":false,"coming":5,"waiting":2}],
         "invitations":[]}
        """;

    private static string Id(string role, string id) => role == "Player" ? "null" : $"\"{id}\"";

    private IRenderedComponent<SquadPage> OpenTeam(string role)
    {
        Api.On("GET api/me/squads", HttpStatusCode.OK, Mine(role));
        Api.On($"GET api/squads/{Squad}", HttpStatusCode.OK, Detail(role));
        var page = Open<SquadPage>("/teams");
        page.WaitForElement(".squad-members");
        return page;
    }

    [Fact]
    public void Team_AMemberAnswers_ButHasNoManagersButtons()
    {
        var page = OpenTeam("Player");

        Assert.Equal("Kartallar", page.Find("h1").TextContent);
        Assert.Contains("Kadıköy, 2 üye, Dengeli", page.Find(".squad-title").TextContent);
        Assert.Contains("Moda Halısaha. 5 kişi varım dedi, 2 kişiden cevap yok.", page.Find("[data-squad-match]").TextContent);
        Assert.NotNull(page.Find("[data-coming='yes']"));
        Assert.Empty(page.FindAll("[data-choose], [data-invite], [data-open-match], [data-member], [data-edit], [data-close-team]"));
        Assert.NotNull(page.Find("[data-leave]"));
    }

    [Fact]
    public void Team_TheCaptainManages_RemovingAsksFirst()
    {
        Api.On($"DELETE api/squads/{Squad}/members/{Mert}", NoContent);
        var page = OpenTeam("Captain");
        Assert.Equal($"/matches/new?team={Squad}", page.Find("[data-open-match]").GetAttribute("href"));
        Assert.Empty(page.FindAll("[data-leave]")); // kaptan önce devreder ya da kapatır

        page.Find("[data-member]").Click();
        page.Find("[data-remove]").Click();
        Assert.DoesNotContain($"DELETE api/squads/{Squad}/members/{Mert}", Api.Routes);
        page.Find("[data-confirm]").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K. takımdan çıkarıldı.", page.Find(".notice").TextContent));
        Assert.Contains($"DELETE api/squads/{Squad}/members/{Mert}", Api.Routes);
    }

    [Fact]
    public void Team_AnError_IsInTurkish()
    {
        Api.On($"POST api/squads/{Squad}/close", () => FakeApi.Problem(HttpStatusCode.Conflict, "squad.has_upcoming_match"));
        var page = OpenTeam("Captain");

        page.Find("[data-close-team]").Click();
        page.Find("[data-confirm]").Click();

        page.WaitForAssertion(() => Assert.Contains("Takımın yaklaşan maçı var. Önce onu iptal et.", page.Find(".error-box").TextContent));
    }

    [Fact]
    public void WithoutATeam_TheTabOffersToCreateOne()
    {
        Api.On("GET api/me/squads", HttpStatusCode.OK, """{"squads":[],"invitations":[]}""");

        var page = Open<SquadPage>("/teams");

        page.WaitForAssertion(() => Assert.Equal("/teams/new", page.Find("[data-create]").GetAttribute("href")));
    }

    // ---- Takım kur ----

    [Fact]
    public void Create_ChecksTheName_ThenGoesToTheInvitations()
    {
        Api.On("GET api/me", HttpStatusCode.OK, """
            {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"a@example.com","firstName":"Ahmet","lastName":"Yılmaz","phoneNumber":null,"isAdmin":false,
             "profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"},"playerCode":"HS-7K3M-Q9TR","rating":null,"reliability":null}}
            """);
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"}]""");
        Api.On("POST api/squads", HttpStatusCode.Created, $$"""{"id":"{{Squad}}"}""");
        var page = Open<SquadFormPage>("/teams/new");

        page.WaitForElement("#team-name").Input("ab");
        page.Find("form").Submit();
        Assert.Equal("Takım adı 3 ile 24 karakter arasında olmalı.", page.Find(".field-error").TextContent);
        Assert.DoesNotContain("POST api/squads", Api.Routes);

        page.Find("#team-name").Input("Yurt Spor");
        page.Find("[data-color='Red']").Click();
        page.Find("[data-tempo='Casual']").Click();
        Assert.Equal("YS", page.Find(".squad-shirt text").TextContent);
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal($"/teams/{Squad}/invite?new=true", CurrentPath));
        Assert.Equal("""{"name":"Yurt Spor","districtId":439,"color":"Red","tempo":"Casual"}""", BodyOf("POST api/squads"));
    }

    // ---- Bağlantı ----

    private IRenderedComponent<SquadLinkPage> OpenLink(bool member = false)
    {
        Api.On("GET api/squad-links/tok-1", HttpStatusCode.OK, $$"""
            {"squadId":"{{Squad}}","name":"Kartallar","color":"Blue","districtName":"Kadıköy","tempo":null,"memberCount":9,"captainName":"Ahmet Y.","expiresAt":"2026-12-11T12:00:00+00:00","isMember":{{(member ? "true" : "false")}}}
            """);
        Navigation.NavigateTo("/t/tok-1");
        var page = Render<SquadLinkPage>(p => p.Add(x => x.Token, "tok-1"));
        page.WaitForElement(".squad-invite");
        return page;
    }

    [Fact]
    public void Link_Anonymous_SeesTheTeam_AndComesBackHere()
    {
        Tokens.Clear();

        var page = OpenLink();

        Assert.Contains("Ahmet Y. seni takımına çağırıyor", page.Find(".squad-invite-top").TextContent);
        Assert.Equal("/register?returnUrl=%2Ft%2Ftok-1", page.Find("[data-register]").GetAttribute("href"));
        Assert.Equal("/login?returnUrl=%2Ft%2Ftok-1", page.Find("[data-login]").GetAttribute("href"));
    }

    [Fact]
    public void Link_OpeningDoesNotJoin_OneTapDoes()
    {
        Api.On("POST api/squad-links/tok-1/accept", HttpStatusCode.OK, $$"""{"squadId":"{{Squad}}","name":"Kartallar","alreadyMember":false}""");
        var page = OpenLink();
        Assert.DoesNotContain("POST api/squad-links/tok-1/accept", Api.Routes);

        page.Find("[data-join]").Click();

        page.WaitForAssertion(() => Assert.Equal($"/teams/{Squad}", CurrentPath));
    }

    [Fact]
    public void Link_AMember_GoesToTheTeam_AndARemovedOneIsToldHowToReturn()
    {
        Assert.NotNull(OpenLink(member: true).Find("[data-open-team]"));

        Api.On("POST api/squad-links/tok-1/accept", () => FakeApi.Problem(HttpStatusCode.Conflict, "squad.removed_before"));
        var page = OpenLink();
        page.Find("[data-join]").Click();
        page.WaitForAssertion(() => Assert.Contains("kaptanın sana özel davet göndermesi gerekir", page.Find(".form-error").TextContent));
    }

    // ---- Kadroyu seç ----

    private IRenderedComponent<SquadRosterPage> OpenRoster(int capacity)
    {
        static string Player(string id, string name, string position, string answer, bool organizer = false, bool last = false) =>
            $$"""{"playerId":"{{id}}","displayName":"{{name}}","position":"{{position}}","jersey":null,"answer":{{answer}},"onRoster":{{(organizer ? "true" : "false")}},"isOrganizer":{{(organizer ? "true" : "false")}},"wasInLastRoster":{{(last ? "true" : "false")}},"role":"{{(organizer ? "Captain" : "Player")}}"}""";

        Api.On($"GET api/matches/{Match}/squad-roster", HttpStatusCode.OK, $$"""
            {"matchId":"{{Match}}","squad":{{Badge}},"startsAt":"2026-12-05T17:00:00+00:00","venueName":"Moda Halısaha","capacity":{{capacity}},"guestCount":0,"isOpen":true,"isListed":false,"announcedAt":null,"outsiders":[],
             "players":[{{Player(Ahmet, "Ahmet Y.", "Midfielder", "null", organizer: true)}},{{Player(Mert, "Mert K.", "Forward", "true")}},{{Player(Emre, "Emre K.", "Goalkeeper", "true", last: true)}},{{Player(Can, "Can D.", "Defender", "false")}}]}
            """);
        Api.On($"PUT api/matches/{Match}/squad-roster", NoContent);
        Navigation.NavigateTo($"/matches/{Match}/squad");
        var page = Render<SquadRosterPage>(p => p.Add(x => x.MatchId, Guid.Parse(Match)));
        page.WaitForElement("[data-announce]");
        return page;
    }

    [Fact]
    public void Roster_WhenEveryoneFits_AllAreChosen_AndTheOpenSpotIsOffered()
    {
        var page = OpenRoster(capacity: 5);

        Assert.Equal("3 / 5 seçildi", page.Find("[data-count]").TextContent);
        Assert.Contains("Kaleci var", page.Find(".squad-pick-count").TextContent);
        Assert.Contains("Can D.", page.Find("[data-not-coming]").TextContent);
        Assert.Equal(3, page.FindAll("[data-pick]").Count); // "yokum" diyen seçilemez
        page.Find("[data-announce]").Click();

        page.WaitForAssertion(() => Assert.Equal($"/matches/{Match}", CurrentPath));
        using var body = JsonDocument.Parse(BodyOf($"PUT api/matches/{Match}/squad-roster"));
        Assert.True(body.RootElement.GetProperty("listOpenSpots").GetBoolean());
        Assert.Equal(3, body.RootElement.GetProperty("playerIds").GetArrayLength());
    }

    [Fact]
    public void Roster_WhenThereAreTooMany_TheManagerChooses_UpToTheLimit()
    {
        var page = OpenRoster(capacity: 2);
        Assert.Equal("1 / 2 seçildi", page.Find("[data-count]").TextContent);
        Assert.Contains("Kaleci lazım", page.Find(".squad-pick-count").TextContent);
        Assert.True(page.Find($"[data-pick='{Ahmet}']").HasAttribute("disabled")); // organizatör hep kadroda

        page.Find("[data-last]").Click(); // geçen maçın kadrosu: Emre

        Assert.Equal("2 / 2 seçildi", page.Find("[data-count]").TextContent);
        Assert.Equal("true", page.Find($"[data-pick='{Emre}']").GetAttribute("aria-pressed"));
        Assert.True(page.Find($"[data-pick='{Mert}']").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("#list-open")); // boş yer yok
    }

    // ---- Maç sayfası ----

    private IRenderedComponent<MatchPage> OpenMatch(string relation, string squad, string actions = "")
    {
        Api.On($"GET api/matches/{Match}/roster", HttpStatusCode.OK, """{"players":[],"externalPlayerCount":0}""");
        Api.On($"GET api/matches/{Match}", HttpStatusCode.OK, $$"""
            {"id":"{{Match}}","type":"WithOpponent","state":"Open","startsAt":"2026-12-04T17:00:00+00:00","capacity":7,"teamSize":7,"missingPlayers":3,"description":null,
             "organizer":{"displayName":"Ahmet Y."},"viewer":{"relation":"{{relation}}","requestId":null,"actions":[{{actions}}]},"tempo":"Competitive",
             "venue":{"id":7,"name":"Moda Halısaha","address":"Moda Cd.","latitude":40.98,"longitude":29.03,"isActive":true,"district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"} },
             "squad":{"id":"{{Squad}}","name":"Kartallar","color":"Blue",{{squad}} } }
            """);
        Navigation.NavigateTo($"/matches/{Match}");
        var page = Render<MatchPage>(p => p.Add(x => x.MatchId, Guid.Parse(Match)));
        page.WaitForElement(".viewer");
        return page;
    }

    [Fact]
    public void MatchPage_AMemberIsAsked_InsteadOfApplying()
    {
        var page = OpenMatch("None", """
            "isAnnounced":false,"isListed":true,"isMember":true,"canManage":false,"myAnswer":null,"coming":4,"waiting":3
            """, "\"Apply\"");

        Assert.Contains("Kartallar maç yapıyor, var mısın?", page.Find("[data-squad-question]").TextContent);
        Assert.Contains("Rekabetçi", page.Find(".match-head").TextContent);
        Assert.Empty(page.FindAll("[data-action='Apply'], [data-choose], [data-report-squad]"));
    }

    [Fact]
    public void MatchPage_LeavingTheRoster_AsksFirst()
    {
        Api.On($"PUT api/matches/{Match}/answer", NoContent);
        var page = OpenMatch("Participant", """
            "isAnnounced":true,"isListed":false,"isMember":true,"canManage":false,"myAnswer":true,"coming":7,"waiting":0
            """, "\"Leave\"");
        Assert.Empty(page.FindAll("[data-action='Leave']")); // aynı iş iki düğmede olmasın

        page.Find("[data-coming='no']").Click();
        Assert.DoesNotContain($"PUT api/matches/{Match}/answer", Api.Routes);
        page.Find("[data-confirm-decline]").Click();

        page.WaitForAssertion(() => Assert.Equal("""{"coming":false}""", BodyOf($"PUT api/matches/{Match}/answer")));
    }

    [Fact]
    public void MatchPage_AStrangerSeesThatItIsClosed_AndMayReportTheName()
    {
        Api.On($"POST api/squads/{Squad}/reports", NoContent);
        var page = OpenMatch("None", """
            "isAnnounced":false,"isListed":false,"isMember":false,"canManage":false,"myAnswer":null,"coming":null,"waiting":null
            """);

        Assert.Equal("Bu maçın kadrosunu takım kendi kuruyor, başvuruya kapalı.", page.Find(".viewer-text").TextContent);
        Assert.Empty(page.FindAll("[data-squad-question]"));
        page.Find("[data-report-squad]").Click();
        page.Find("[data-send-report]").Click();
        page.WaitForAssertion(() => Assert.Contains("Bildirildi", page.Find(".notice").TextContent));
    }

    [Fact]
    public void MatchPage_NotChosen_IsNeverCalledASubstitute()
    {
        var page = OpenMatch("None", """
            "isAnnounced":true,"isListed":false,"isMember":true,"canManage":false,"myAnswer":true,"coming":9,"waiting":0
            """);

        Assert.Contains("Bu maç kadro doldu, yer açılırsa haber veririz.", page.Find("[data-squad-question]").TextContent);
        Assert.DoesNotContain("yedek", page.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Bul, maç aç, metinler ----

    [Fact]
    public void Search_TheTempoFilter_IsInTheAddress_AndUntaggedMatchesAreApart()
    {
        static string Item(string id, string tempo) => $$"""
            {"id":"{{id}}","type":"Mixed","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,"teamSize":7,"missingPlayers":3,"venue":{"id":7,"name":"Moda Halısaha","district":"Kadıköy"},
             "distanceKm":null,"myStatus":null,"friends":null,"pricePerPlayer":null,"tempo":{{tempo}},"squad":null}
            """;
        Api.On("POST api/matches/search", HttpStatusCode.OK, $$"""{"items":[{{Item(Match, "\"Casual\"")}},{{Item(Mert, "null")}}],"page":1,"pageSize":20,"hasMore":false}""");
        var page = Open<Search>("/search");
        page.WaitForElement(".match-card");
        Assert.Empty(page.FindAll("[data-untagged]"));

        page.Find("[data-tempo='Casual']").Click();

        Assert.Equal("/search?tempo=Casual", CurrentPath);
        page.WaitForAssertion(() => Assert.Equal("""{"page":1,"tempo":"Casual"}""", BodyOf("POST api/matches/search")));
        page.WaitForAssertion(() => Assert.Equal("Temposu yazılmamış", page.Find("[data-untagged]").TextContent));
    }

    [Theory]
    [InlineData("Yurt Spor", "YS")]
    [InlineData("istanbul gücü", "İG")]
    [InlineData("Kartallar", "KA")]
    [InlineData("ışık", "IŞ")]
    [InlineData("", "")]
    public void TheShirtLetters_AreTurkish(string name, string letters) => Assert.Equal(letters, SquadText.Letters(name));

    // ---- Yönetici ----

    [Fact]
    public void Admin_ResetsAReportedName_AndClosingAsksFirst()
    {
        SignInAsAdmin();
        Api.On("GET api/admin/reports", HttpStatusCode.OK, "[]");
        Api.On("GET api/admin/reports/open-count", HttpStatusCode.OK, """{"count":1}""");
        Api.On("GET api/admin/squad-reports", HttpStatusCode.OK, $$"""
            [{"squadId":"{{Squad}}","name":"Kötü Ad","isClosed":false,"memberCount":5,"upcomingMatches":1,"firstReportedAt":"2026-12-04T10:00:00+00:00","reports":[{"reportedName":"Kötü Ad","note":"Küfür","createdAt":"2026-12-04T10:00:00+00:00"}]}]
            """);
        Api.On($"POST api/admin/squads/{Squad}/moderation", NoContent);
        var page = Open<AdminReports>("/admin/reports");

        page.WaitForElement("[data-moderate='Close']").Click();
        Assert.DoesNotContain($"POST api/admin/squads/{Squad}/moderation", Api.Routes);
        page.Find(".sheet .secondary").Click();
        page.Find("[data-moderate='ResetName']").Click();

        page.WaitForAssertion(() => Assert.Equal("Kötü Ad adı sıfırlandı, kaptana haber gitti.", page.Find("[data-done]").TextContent));
        Assert.Equal("""{"action":"ResetName"}""", BodyOf($"POST api/admin/squads/{Squad}/moderation"));
    }
}
