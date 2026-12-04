using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Puan ver (Dilim 14, karar 4A): kime verebileceğini sunucu söyler; puan bir kez verilir, önce sorulur.</summary>
public sealed class RateMatchPageTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");
    private static readonly Guid Emre = Guid.Parse("55555555-aaaa-4aaa-8aaa-555555555555");
    private static readonly Guid Ahmet = Guid.Parse("66666666-aaaa-4aaa-8aaa-666666666666");
    private static readonly string Sheet = $"GET api/matches/{MatchId}/ratings/mine";
    private static readonly string Rate = $"POST api/matches/{MatchId}/ratings";

    public RateMatchPageTests() => SignIn();

    [Fact]
    public void PickingAScore_ThenSending_AsksFirst_AndGivingUpSendsNothing()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        Api.On(Rate, () =>
        {
            Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "4"));
            return FakeApi.Json(HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        });
        var page = OpenRate();
        page.WaitForElement($"li[data-player='{Emre}'] .scores");
        Assert.Empty(page.FindAll($"li[data-player='{Emre}'] [data-send]")); // önce puan seç

        page.Find($"li[data-player='{Emre}'] [data-score='4']").Click();
        Assert.Equal("true", page.Find($"li[data-player='{Emre}'] [data-score='4']").GetAttribute("aria-pressed"));
        page.Find($"li[data-player='{Emre}'] [data-send]").Click();
        Assert.Equal("Emre D. için 4 puan verilsin mi?", page.Find("#rate-title").TextContent);
        page.Find(".sheet .secondary").Click();
        Assert.DoesNotContain(Rate, Api.Routes);

        page.Find($"li[data-player='{Emre}'] [data-send]").Click();
        page.Find(".sheet .primary").Click();

        page.WaitForAssertion(() => Assert.Equal("Verdiğin puan: 4", page.Find($"li[data-player='{Emre}'] [data-given]").TextContent));
        Assert.Equal($$"""{"rateeId":"{{Emre}}","score":4}""", Api.Requests.Single(r => r.Route == Rate).Body);
        Assert.Equal("Emre D. için puanın kaydedildi.", page.Find(".notice").TextContent);
    }

    [Fact]
    public void ARatedPlayer_ShowsTheScore_WithoutButtons()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "3"));

        var page = OpenRate();

        page.WaitForAssertion(() => Assert.Equal("Verdiğin puan: 3", page.Find($"li[data-player='{Emre}'] [data-given]").TextContent));
        Assert.Empty(page.FindAll($"li[data-player='{Emre}'] button"));
        Assert.NotEmpty(page.FindAll($"li[data-player='{Ahmet}'] [data-score]"));
    }

    [Fact]
    public void NotMarkedPresent_SaysWhatIsNeeded()
    {
        Api.On(Sheet, HttpStatusCode.OK, """{"canRate":false,"ratableUntil":"2026-12-10T12:00:00+00:00","players":[]}""");

        var page = OpenRate();

        page.WaitForAssertion(() => Assert.Equal("Puan verebilmek için organizatörün seni “geldi” işaretlemesi gerekir.", page.Find(".hint").TextContent));
        Assert.Empty(page.FindAll(".ratings"));
    }

    [Fact]
    public void AfterTheWindow_TheListIsReadOnly()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: false, emreScore: "5"));

        var page = OpenRate();

        page.WaitForAssertion(() => Assert.Equal("Puan verme süresi doldu.", page.Find(".hint").TextContent));
        Assert.Empty(page.FindAll(".ratings button"));
    }

    [Fact]
    public void ARefusal_IsShownInTurkish()
    {
        Api.On(Sheet, HttpStatusCode.OK, SheetJson(canRate: true, emreScore: "null"));
        Api.On(Rate, () => FakeApi.Problem(HttpStatusCode.Conflict, "rating.already_rated"));
        var page = OpenRate();
        page.WaitForElement($"li[data-player='{Emre}'] .scores");

        page.Find($"li[data-player='{Emre}'] [data-score='2']").Click();
        page.Find($"li[data-player='{Emre}'] [data-send]").Click();
        page.Find(".sheet .primary").Click();

        page.WaitForAssertion(() => Assert.Equal("Bu oyuncuya zaten puan verdin.", page.Find(".error-box p").TextContent));
    }

    private IRenderedComponent<RateMatch> OpenRate()
    {
        Navigation.NavigateTo($"/matches/{MatchId}/rate");
        return Render<RateMatch>(p => p.Add(m => m.MatchId, MatchId));
    }

    private static string SheetJson(bool canRate, string emreScore) => $$$"""
        {"canRate":{{{(canRate ? "true" : "false")}}},"ratableUntil":"2026-12-10T12:00:00+00:00","players":[
          {"playerId":"{{{Ahmet}}}","displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"myScore":null},
          {"playerId":"{{{Emre}}}","displayName":"Emre D.","position":"Defender","isOrganizer":false,"myScore":{{{emreScore}}}}]}
        """;
}
