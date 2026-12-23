using System.Net;
using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Components.Manage;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using MatchType = Halisaha.Web.Api.MatchType;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Skor, gol ve asist ekranları (Dilim 30).</summary>
public sealed class StatsPagesTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private const string Ahmet = "11111111-1111-1111-1111-111111111111";
    private const string Mert = "22222222-2222-2222-2222-222222222222";
    private const string Eren = "33333333-3333-3333-3333-333333333333";
    private const string StatsRoute = "GET api/matches/aaaaaaaa-0000-0000-0000-000000000001/stats";
    private const string ApproveRoute = "PUT api/matches/aaaaaaaa-0000-0000-0000-000000000001/stats/approvals";
    private const string ScoreRoute = "PUT api/matches/aaaaaaaa-0000-0000-0000-000000000001/score";
    private const string MineRoute = "PUT api/matches/aaaaaaaa-0000-0000-0000-000000000001/stats/mine";

    public StatsPagesTests() => SignIn();

    private static string Sheet(string score = """{"a":4,"b":2}""", bool open = true) => $$$"""
        {"type":"Mixed","score":{{{score}}},"organizerName":"Ahmet Y.","scorers":[],"mine":null,"declarableUntil":null,
         "approvals":{"openUntil":"2026-12-18T12:00:00+00:00","isOpen":{{{(open ? "true" : "false")}}},"players":[
           {"playerId":"{{{Ahmet}}}","displayName":"Ahmet Y.","isMe":true,"team":"A","declared":{"goals":1,"assists":0},"approved":null},
           {"playerId":"{{{Mert}}}","displayName":"Mert K.","isMe":false,"team":"A","declared":{"goals":3,"assists":1},"approved":null}],
          "guests":[{"guestId":"{{{Eren}}}","displayName":"Eren E.","team":"B","line":null}]}}
        """;

    private IRenderedComponent<ManageStats> Manage(string sheet)
    {
        Api.On(StatsRoute, HttpStatusCode.OK, sheet);
        Api.On(ApproveRoute, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On(ScoreRoute, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        return Render<ManageStats>(p => p.Add(m => m.MatchId, MatchId));
    }

    [Fact]
    public void AllCorrect_SendsWhatEveryoneWrote_IncludingMine()
    {
        var card = Manage(Sheet());

        Assert.Equal("Hepsi doğru (2)", card.Find("[data-approve-all]").TextContent);
        card.Find("[data-approve-all]").Click();

        Assert.Equal(
            $$"""{"players":[{"playerId":"{{Ahmet}}","declaredGoals":1,"declaredAssists":0,"goals":1,"assists":0},{"playerId":"{{Mert}}","declaredGoals":3,"declaredAssists":1,"goals":3,"assists":1}],"guests":[]}""",
            Api.Requests.Last(r => r.Route == ApproveRoute).Body);
    }

    [Fact]
    public void ACorrection_SendsBothValues()
    {
        var card = Manage(Sheet());

        card.Find($"[data-approval='{Mert}'] [data-edit]").Click();
        card.Find($"[data-approval='{Mert}'] [data-stepper=goals] [data-minus]").Click();
        card.Find($"[data-approval='{Mert}'] [data-save]").Click();

        Assert.Equal(
            $$"""{"players":[{"playerId":"{{Mert}}","declaredGoals":3,"declaredAssists":1,"goals":2,"assists":1}],"guests":[]}""",
            Api.Requests.Last(r => r.Route == ApproveRoute).Body);
    }

    [Fact]
    public void ThePlusOnesGoals_AreWrittenByTheOrganizer()
    {
        var card = Manage(Sheet());

        card.Find($"[data-approval='{Eren}'] [data-edit]").Click();
        card.Find($"[data-approval='{Eren}'] [data-stepper=goals] [data-plus]").Click();
        card.Find($"[data-approval='{Eren}'] [data-save]").Click();

        Assert.Equal($$"""{"players":[],"guests":[{"guestId":"{{Eren}}","goals":1,"assists":0}]}""", Api.Requests.Last(r => r.Route == ApproveRoute).Body);
    }

    [Fact]
    public void WithoutAScore_ApprovingWaits_AndSavingTheScoreSendsIt()
    {
        var card = Manage(Sheet(score: "null"));

        Assert.True(card.Find("[data-approve-all]").HasAttribute("disabled"));
        Assert.Contains("önce skoru gir", card.Find("[data-score-first]").TextContent);

        card.Find("[data-stepper=score-a] [data-plus]").Click();
        card.Find("[data-save-score]").Click();

        Assert.Equal("""{"scoreA":1,"scoreB":0}""", Api.Requests.Last(r => r.Route == ScoreRoute).Body);
    }

    [Fact]
    public void TooManyGoals_NamesTheTeamAndTheNumber()
    {
        var card = Manage(Sheet());
        Api.On(ApproveRoute, HttpStatusCode.Conflict,
            """{"status":409,"code":"stats.exceeds_score","overflows":[{"team":"A","kind":"Goals","excess":2},{"team":"B","kind":"Assists","excess":1}]}""");

        card.Find("[data-approve-all]").Click();

        Assert.Equal(
            "Takım 1: goller skordan 2 fazla. Takım 2: asistler skordan 1 fazla. Skoru ya da golleri düzelt.",
            card.Find("[data-stats-problem]").TextContent);
    }

    [Fact]
    public void ADeclarationChangedMeanwhile_ReadsTheListAgain()
    {
        var card = Manage(Sheet());
        Api.On(ApproveRoute, () => FakeProblem("stats.declaration_changed"));

        card.Find("[data-approve-all]").Click();

        Assert.Equal(2, Api.Routes.Count(r => r == StatsRoute));
        Assert.Contains("Liste yenilendi", card.Find("[data-stats-problem]").TextContent);
    }

    [Fact]
    public void AfterTheWindow_NothingCanBePressed()
    {
        var card = Manage(Sheet(open: false));

        Assert.Empty(card.FindAll("[data-approve-all], [data-edit], [data-save-score]"));
        Assert.All(card.FindAll("button"), b => Assert.True(b.HasAttribute("disabled")));
    }

    [Fact]
    public void MyOwn_IsWrittenOnTheMatchPage()
    {
        Api.On(MineRoute, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var changed = 0;
        var card = Render<MyMatchStatsCard>(p => p
            .Add(c => c.MatchId, MatchId)
            .Add(c => c.Stats, Result(new MyMatchStats(null, null), until: Clock.GetUtcNow().AddDays(3)))
            .Add(c => c.OnChanged, () => changed++));

        card.Find("[data-stepper=goals] [data-plus]").Click();
        card.Find("[data-stepper=goals] [data-plus]").Click();
        card.Find("[data-stepper=assists] [data-plus]").Click();
        card.Find("[data-declare]").Click();

        Assert.Equal("""{"goals":2,"assists":1}""", Api.Requests.Last(r => r.Route == MineRoute).Body);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void ZeroGoals_CanBeWrittenToo()
    {
        var card = Render<MyMatchStatsCard>(p => p
            .Add(c => c.MatchId, MatchId)
            .Add(c => c.Stats, Result(new MyMatchStats(null, null), until: Clock.GetUtcNow().AddDays(3))));

        Assert.False(card.Find("[data-declare]").HasAttribute("disabled"));
    }

    [Fact]
    public void ACorrectedPlayer_SeesBothValues()
    {
        var card = Render<MyMatchStatsCard>(p => p
            .Add(c => c.MatchId, MatchId)
            .Add(c => c.Stats, Result(new MyMatchStats(new StatLine(3, 0), new StatLine(2, 0)), until: null)));

        Assert.Equal("2 gol · onaylandı", card.Find("[data-approved]").TextContent);
        Assert.Contains("“3 gol” yazmıştın", card.Find("[data-corrected]").TextContent);
        Assert.Empty(card.FindAll("button"));
    }

    [Fact]
    public void TheResult_MarksWhatIsStillWaiting()
    {
        var stats = Result(null, null) with
        {
            Score = new MatchScore(4, 2),
            Scorers =
            [
                new Scorer("Mert K.", false, true, Team.A, 2, 1, false),
                new Scorer("Can Ş.", false, false, Team.A, 1, 0, true),
                new Scorer(null, true, false, Team.B, 1, 0, false),
            ],
        };

        var result = Render<MatchResult>(p => p.Add(r => r.Stats, stats));

        Assert.Equal("Takım 1 4, Takım 2 2", result.Find("[data-score]").GetAttribute("aria-label"));
        Assert.Equal(["Mert K. (sen)", "Can Ş.", "Ahmet Y.'nin +1'i"], result.FindAll("[data-scorer] b").Select(b => b.TextContent));
        Assert.Single(result.FindAll(".pending-tag"));
        Assert.Equal("onay bekliyor", result.Find("[data-scorer].pending .pending-tag").TextContent);
    }

    [Fact]
    public void MyStats_ShowsTotals_HistoryAndMore()
    {
        Api.On("GET api/me/stats", HttpStatusCode.OK, """
            {"totals":{"matches":4,"goals":6,"assists":2,"mvps":1,"won":2,"drawn":0,"lost":1},"page":1,"hasMore":true,"matches":[
              {"matchId":"aaaaaaaa-0000-0000-0000-000000000001","startsAt":"2026-12-01T18:00:00+00:00","venueName":"Demo Saha","type":"Mixed",
               "ourScore":3,"theirScore":5,"outcome":"Lost","line":{"goals":2,"assists":0},"pending":true,"mvp":true}]}
            """);

        var page = Open<MyStatsPage>("/me/stats");

        Assert.Equal(["4", "6", "2", "1", "1,5", "0,5"], page.FindAll(".stat-value").Select(v => v.TextContent));
        Assert.Contains("2 galibiyet · 0 beraberlik · 1 mağlubiyet", page.Find("[data-record]").TextContent);
        Assert.Contains("Skoru girilen 3 maçtan", page.Find("[data-record]").TextContent);
        var row = page.Find("[data-played]");
        Assert.Contains("3–5", row.TextContent);
        Assert.Contains("2 gol · onay bekliyor", row.TextContent);

        page.Find("[data-more]").Click();
        Assert.Contains("/api/me/stats?page=2", Api.Urls);
    }

    [Fact]
    public void Ranking_IsSwitchedOnTheServer_AndMarksMe()
    {
        Api.On("GET api/me/friends/ranking", HttpStatusCode.OK, $$"""
            [{"rank":1,"userId":"{{Mert}}","displayName":"Mert K.","isMe":false,"matches":4,"goals":6,"assists":1},
             {"rank":2,"userId":"{{Ahmet}}","displayName":"Ahmet Y.","isMe":true,"matches":3,"goals":2,"assists":5}]
            """);

        var ranking = Render<FriendRanking>();

        Assert.Equal(["6 gol", "2 gol"], ranking.FindAll(".rank-value").Select(v => v.TextContent));
        Assert.Equal(Ahmet, ranking.Find("li.me").GetAttribute("data-ranked"));

        ranking.Find("[data-by=Assists]").Click();
        Assert.Equal("/api/me/friends/ranking?by=Assists", Api.Urls[^1]);
        Assert.Equal(["1 asist", "5 asist"], ranking.FindAll(".rank-value").Select(v => v.TextContent));
    }

    [Theory]
    [InlineData(0, 0, "Gol ve asist yok")]
    [InlineData(2, 0, "2 gol")]
    [InlineData(0, 1, "1 asist")]
    [InlineData(2, 1, "2 gol · 1 asist")]
    public void ALine_LeavesOutZeros(int goals, int assists, string text) => Assert.Equal(text, StatsText.Line(goals, assists));

    [Theory]
    [InlineData(NotificationType.StatsRequested, "Maç bitti: golünü ve asistini yaz", "/matches/aaaaaaaa-0000-0000-0000-000000000001")]
    [InlineData(NotificationType.StatsAwaitingApproval, "Onayını bekleyen gol ve asistler var", "/matches/aaaaaaaa-0000-0000-0000-000000000001/manage")]
    [InlineData(NotificationType.StatsCorrected, "Ahmet Y. yazdığın gol ya da asisti düzeltti", "/matches/aaaaaaaa-0000-0000-0000-000000000001")]
    public void TheNotifications_SayWhatToDo_AndGoThere(NotificationType type, string sentence, string href)
    {
        var notification = new Notification(Guid.NewGuid(), type, MatchId, "Ahmet Y.", Clock.GetUtcNow(), "Saha", Clock.GetUtcNow(), false);

        Assert.Equal((sentence, href), (NotificationText.Sentence(notification), NotificationText.Href(notification)));
    }

    private static MatchStats Result(MyMatchStats? mine, DateTimeOffset? until) => new(MatchType.Mixed, null, "Ahmet Y.", [], mine, until, null);

    private static HttpResponseMessage FakeProblem(string code) => TestDoubles.FakeApi.Problem(HttpStatusCode.Conflict, code);
}
