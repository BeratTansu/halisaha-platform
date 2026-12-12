using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Maçı puanla (Dilim 22, N22-V2 A; Dilim 14'ün sayfası): kart yerinde açılır, yıldız → "Devam" → özellikler genel puanla dolu
/// → "Tamam". Kime, hangi özellikler, hangi sırayla sunucu söyler. Üstte maçın oyuncusu oylaması.
/// Emre defansta sağda (beş özellik), Ahmet kalede (yalnızca Kalecilik); sunucunun sırası Emre, Ahmet.
/// </summary>
public sealed class RateMatchPageTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");
    private static readonly Guid Emre = Guid.Parse("55555555-aaaa-4aaa-8aaa-555555555555");
    private static readonly Guid Ahmet = Guid.Parse("66666666-aaaa-4aaa-8aaa-666666666666");
    private static readonly Guid Mert = Guid.Parse("77777777-aaaa-4aaa-8aaa-777777777777");
    private static readonly Guid Eren = Guid.Parse("88888888-aaaa-4aaa-8aaa-888888888888");
    private static readonly Guid Unnamed = Guid.Parse("99999999-aaaa-4aaa-8aaa-999999999999");
    private static readonly string Sheet = $"GET api/matches/{MatchId}/ratings/mine";
    private static readonly string Rate = $"POST api/matches/{MatchId}/ratings";
    private static readonly string Vote = $"POST api/matches/{MatchId}/mvp-vote";
    private const string Field = """["Pace","Shooting","Passing","Technique","Defending"]""";

    public RateMatchPageTests() => SignIn();

    [Fact]
    public void TheCard_OpensInPlace_StarsThenContinue_AttributesStartAtTheScore_AndTamamSendsWhatMoved()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        Api.On(Rate, () =>
        {
            Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "4"));
            return FakeApi.Json(HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        });
        var page = OpenRate();
        page.WaitForElement($"li[data-player='{Emre}'] [data-open]").Click();

        Assert.Empty(page.FindAll($"li[data-player='{Emre}'] [data-next]")); // önce genel puan
        page.Find($"li[data-player='{Emre}'] [data-score='4']").Click();
        page.Find($"li[data-player='{Emre}'] [data-next]").Click();
        Assert.Equal(["4", "4", "4", "4", "4"], page.FindAll($"li[data-player='{Emre}'] [data-value]").Select(v => v.TextContent));
        page.Find("[data-attribute='Pace'] [data-plus]").Click();
        page.Find("[data-attribute='Defending'] [data-minus]").Click();
        page.Find("[data-attribute='Defending'] [data-minus]").Click();
        Assert.Equal("değişti", page.Find("[data-attribute='Pace'] .changed-tag").TextContent);
        Assert.Equal("", page.Find("[data-attribute='Shooting'] .changed-tag").TextContent);
        page.Find($"li[data-player='{Emre}'] [data-send]").Click();

        page.WaitForAssertion(() => Assert.Equal("Verdiğin puan: 4 ✓", page.Find($"li[data-player='{Emre}'] [data-given]").TextContent));
        Assert.Equal(
            $$"""{"rateeId":"{{Emre}}","score":4,"attributes":[{"attribute":"Pace","value":5,"changed":true},{"attribute":"Shooting","value":4,"changed":false},{"attribute":"Passing","value":4,"changed":false},{"attribute":"Technique","value":4,"changed":false},{"attribute":"Defending","value":2,"changed":true}]}""",
            Api.Requests.Single(r => r.Route == Rate).Body);
        Assert.Equal("Emre D. için puanın kaydedildi.", page.Find(".notice").TextContent);
    }

    [Fact]
    public void ChangingTheScore_MovesTheUntouchedAttributes_AndAMovedOneThatMatchesItIsNoLongerChanged()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        var page = OpenRate();
        page.WaitForElement($"li[data-player='{Emre}'] [data-open]").Click();
        page.Find($"li[data-player='{Emre}'] [data-score='4']").Click();
        page.Find($"li[data-player='{Emre}'] [data-next]").Click();
        page.Find("[data-attribute='Pace'] [data-plus]").Click(); // 5

        page.Find($"li[data-player='{Emre}'] [data-score='2']").Click();
        Assert.Equal(["5", "2", "2", "2", "2"], page.FindAll($"li[data-player='{Emre}'] [data-value]").Select(v => v.TextContent));

        page.Find($"li[data-player='{Emre}'] [data-score='5']").Click();
        Assert.Empty(page.FindAll($"li[data-player='{Emre}'] .attribute-row.changed"));

        // Hız genel puana eşit oldu: artık onu izler.
        page.Find($"li[data-player='{Emre}'] [data-score='3']").Click();
        Assert.Equal(["3", "3", "3", "3", "3"], page.FindAll($"li[data-player='{Emre}'] [data-value]").Select(v => v.TextContent));
    }

    [Fact]
    public void TheGoalkeeper_IsRatedOnGoalkeepingOnly_AndEachRowSaysTheRoleInThisMatch()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        var page = OpenRate();

        page.WaitForElement($"li[data-player='{Ahmet}'] [data-open]");
        Assert.Equal("Bu maçta: defans · sağ", page.Find($"li[data-player='{Emre}'] [data-role]").TextContent);
        Assert.Equal("Bu maçta: kaleci · yalnızca Kalecilik", page.Find($"li[data-player='{Ahmet}'] [data-role]").TextContent);
        page.Find($"li[data-player='{Ahmet}'] [data-open]").Click();
        page.Find($"li[data-player='{Ahmet}'] [data-score='3']").Click();
        page.Find($"li[data-player='{Ahmet}'] [data-next]").Click();

        Assert.Equal(["Kalecilik"], page.FindAll($"li[data-player='{Ahmet}'] .attribute-name").Select(n => n.TextContent));
    }

    [Fact]
    public void AnOldMatchWithoutAttributes_SendsTheScoreOnly_FromTheStars()
    {
        Api.On(Sheet, HttpStatusCode.OK, """
            {"canRate":true,"ratableUntil":"2026-12-10T12:00:00+00:00","players":[
              {"playerId":"55555555-aaaa-4aaa-8aaa-555555555555","displayName":"Emre D.","position":"Defender","isOrganizer":false,"myScore":null,
               "playedLine":null,"playedSide":null,"playedOrder":null,"attributes":[]}],"mvp":null}
            """);
        Api.On(Rate, () => FakeApi.Json(HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}"""));
        var page = OpenRate();
        page.WaitForElement("[data-open]").Click();

        page.Find("[data-score='2']").Click();
        Assert.Empty(page.FindAll("[data-next]"));
        page.Find("[data-send]").Click();

        page.WaitForAssertion(() => Assert.Equal($$"""{"rateeId":"{{Emre}}","score":2,"attributes":[]}""", Api.Requests.Single(r => r.Route == Rate).Body));
        Assert.Equal("Defans", page.Find("[data-role]").TextContent);
    }

    [Fact]
    public void ByLine_PutsTheGoalkeeperFirst_LeastRatedKeepsTheServersOrder()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        var page = OpenRate();
        page.WaitForElement(".rate-list");
        Assert.Equal([Emre.ToString(), Ahmet.ToString()], page.FindAll(".rate-list > li").Select(li => li.GetAttribute("data-player")));

        page.Find("[data-order='line']").Click();

        Assert.Equal([Ahmet.ToString(), Emre.ToString()], page.FindAll(".rate-list > li").Select(li => li.GetAttribute("data-player")));
        Assert.Equal("Takımın · 2", page.Find(".rate-head .eyebrow").TextContent);
    }

    [Fact]
    public void ARatedPlayer_ShowsTheScore_WithoutButtons()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "3"));

        var page = OpenRate();

        page.WaitForAssertion(() => Assert.Equal("Verdiğin puan: 3 ✓", page.Find($"li[data-player='{Emre}'] [data-given]").TextContent));
        Assert.Empty(page.FindAll($"li[data-player='{Emre}'] button"));
        Assert.NotEmpty(page.FindAll($"li[data-player='{Ahmet}'] [data-open]"));
    }

    [Fact]
    public void NotMarkedPresent_SaysWhatIsNeeded()
    {
        Api.On(Sheet, HttpStatusCode.OK, """{"canRate":false,"ratableUntil":"2026-12-10T12:00:00+00:00","players":[],"mvp":null}""");

        var page = OpenRate();

        page.WaitForAssertion(() => Assert.Equal("Puan verebilmek için organizatörün seni “geldi” işaretlemesi gerekir.", page.Find(".hint").TextContent));
        Assert.Empty(page.FindAll(".rate-list"));
        Assert.Empty(page.FindAll(".mvp-card"));
    }

    [Fact]
    public void AfterTheWindow_TheListIsReadOnly()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: false, emreScore: "5"));

        var page = OpenRate();

        page.WaitForAssertion(() => Assert.Equal("Puan verme süresi doldu.", page.Find("p.hint:not(.mvp-card .hint)").TextContent));
        Assert.Empty(page.FindAll(".rate-list button"));
    }

    [Fact]
    public void ARefusal_IsShownInTurkish()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        Api.On(Rate, () => FakeApi.Problem(HttpStatusCode.Conflict, "rating.not_teammate"));
        var page = OpenRate();
        page.WaitForElement($"li[data-player='{Emre}'] [data-open]").Click();

        page.Find($"li[data-player='{Emre}'] [data-score='2']").Click();
        page.Find($"li[data-player='{Emre}'] [data-next]").Click();
        page.Find($"li[data-player='{Emre}'] [data-send]").Click();

        page.WaitForAssertion(() => Assert.Equal("Yalnızca kendi takımındakileri puanlayabilirsin.", page.Find(".error-box p").TextContent));
    }

    // ---- Maçın oyuncusu (N22-8) ----

    [Fact]
    public void Mvp_ChipsFromBothTeamsAndThePlusOnes_PickOne_ThenVote()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        Api.On(Vote, () =>
        {
            Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null", myVote: $$"""{"playerId":"{{Mert}}","guestId":null}""", canVote: false));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        var page = OpenRate();
        page.WaitForElement(".mvp-card");

        Assert.Equal(["Ahmet Y.", "Emre D.", "Mert K.", "Eren E. (+1)", "Ahmet Y.'nin +1'i"],
            page.FindAll("[data-mvp-candidate]").Select(c => c.TextContent));
        Assert.True(page.Find("[data-mvp-send]").HasAttribute("disabled"));
        page.Find("[data-mvp-candidate='2']").Click();
        Assert.Equal("true", page.Find("[data-mvp-candidate='2']").GetAttribute("aria-pressed"));
        page.Find("[data-mvp-send]").Click();

        page.WaitForAssertion(() => Assert.Equal("Oyun: Mert K. ✓", page.Find("[data-mvp-voted]").TextContent));
        Assert.Equal($$"""{"playerId":"{{Mert}}","guestId":null}""", Api.Requests.Single(r => r.Route == Vote).Body);
        Assert.Empty(page.FindAll("[data-mvp-candidate]"));
    }

    [Fact]
    public void Mvp_ForAPlusOne_SendsTheGuest_AndAClosedVoteSaysSo()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        Api.On(Vote, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenRate();
        page.WaitForElement("[data-mvp-candidate='3']").Click();
        page.Find("[data-mvp-send]").Click();
        page.WaitForAssertion(() => Assert.Equal($$"""{"playerId":null,"guestId":"{{Eren}}"}""", Api.Requests.Single(r => r.Route == Vote).Body));

        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null", canVote: false));
        var closed = OpenRate();
        closed.WaitForElement("[data-mvp-closed]");
        Assert.Empty(closed.FindAll("[data-mvp-candidate]"));
    }

    private IRenderedComponent<RateMatch> OpenRate()
    {
        Navigation.NavigateTo($"/matches/{MatchId}/rate");
        return Render<RateMatch>(p => p.Add(m => m.MatchId, MatchId));
    }

    private static string SheetJson(bool canRate, string emreScore, string myVote = "null", bool canVote = true) => $$$"""
        {"canRate":{{{(canRate ? "true" : "false")}}},"ratableUntil":"2026-12-10T12:00:00+00:00","players":[
          {"playerId":"{{{Emre}}}","displayName":"Emre D.","position":"Defender","isOrganizer":false,"myScore":{{{emreScore}}},
           "playedLine":"Defender","playedSide":"Right","playedOrder":0,"attributes":{{{Field}}}},
          {"playerId":"{{{Ahmet}}}","displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"myScore":null,
           "playedLine":"Goalkeeper","playedSide":"Center","playedOrder":0,"attributes":["Goalkeeping"]}],
         "mvp":{"canVote":{{{(canVote ? "true" : "false")}}},"votableUntil":"2026-12-05T12:00:00+00:00","myVote":{{{myVote}}},"organizerName":"Ahmet Y.",
          "candidates":[{"playerId":"{{{Ahmet}}}","guestId":null,"displayName":"Ahmet Y."},{"playerId":"{{{Emre}}}","guestId":null,"displayName":"Emre D."},
            {"playerId":"{{{Mert}}}","guestId":null,"displayName":"Mert K."},{"playerId":null,"guestId":"{{{Eren}}}","displayName":"Eren E."},
            {"playerId":null,"guestId":"{{{Unnamed}}}","displayName":null}]}}
        """;
}
