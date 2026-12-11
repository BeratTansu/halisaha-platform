using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Pages;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Dilim 22 (N22-V1 B): profil soruları adım adım; sonda tek istek ve "Seviyeni hesapladık".</summary>
public sealed class SetupPageTests : PageTestContext
{
    private const string Route = "GET api/me/assessment";
    private const string PutRoute = "PUT api/me/assessment";

    private const string PendingJson = """
        {"preferredPosition":"Forward","side":"Any","secondaryPosition":null,"skillLevel":3,"isPending":true,"assessedAt":null,
         "answers":{},"attributes":[],"calculation":null}
        """;

    // Sunucunun hesabı (forvet örneği): 4,2 → 4.
    private const string ResultJson = """
        {"preferredPosition":"Forward","side":"Right","secondaryPosition":"Midfielder","skillLevel":4,"isPending":false,
         "assessedAt":"2026-12-04T12:00:00+00:00",
         "answers":{"Pace":3,"Shooting":4,"Passing":2,"Technique":3,"Defending":1,"Frequency":3,"TeamHistory":1},
         "attributes":[{"attribute":"Pace","value":4,"weight":0.25},{"attribute":"Shooting","value":5,"weight":0.40},
                       {"attribute":"Passing","value":3,"weight":0.10},{"attribute":"Technique","value":4,"weight":0.20},
                       {"attribute":"Defending","value":2,"weight":0.05}],
         "calculation":{"weightedAverage":4.2,"frequencyAdjustment":0,"teamHistoryAdjustment":0}}
        """;

    public SetupPageTests() => SignIn();

    private static void Answer(IRenderedComponent<Setup> page, int answer)
    {
        page.Find($".option[data-answer='{answer}']").Click();
        page.Find("#next, #submit").Click();
    }

    [Fact]
    public void WalksEightSteps_SendsOneRequest_AndShowsTheCalculation()
    {
        Api.On(Route, HttpStatusCode.OK, PendingJson);
        Api.On(PutRoute, HttpStatusCode.OK, ResultJson);
        var page = Open<Setup>("/me/setup");

        page.WaitForAssertion(() => Assert.Equal("1 / 8", page.Find("#progress").TextContent));
        Assert.Equal("true", page.Find("[data-position='Forward']").GetAttribute("aria-pressed")); // kayıttaki mevki
        page.Find("[data-side='Right']").Click();
        page.Find("[data-secondary='Midfielder']").Click();
        page.Find("#next").Click();

        Assert.Equal("2 / 8", page.Find("#progress").TextContent);
        Assert.Equal("Halısahada koşu yarışında genelde…", page.Find("h1").TextContent);
        Assert.NotNull(page.Find("#next").GetAttribute("disabled")); // cevapsız ilerlenmez
        foreach (var answer in new[] { 3, 4, 2, 3, 1, 3 })
        {
            Answer(page, answer);
        }

        Assert.Equal("8 / 8", page.Find("#progress").TextContent);
        Assert.Equal("Bir takımda düzenli oynadın mı?", page.Find("h1").TextContent);
        Assert.Equal(3, page.FindAll(".option").Count);
        Answer(page, 1);

        page.WaitForAssertion(() => Assert.Equal("4", page.Find("#level").TextContent));
        var body = JsonDocument.Parse(Api.Requests.Single(r => r.Route == PutRoute).Body!).RootElement;
        Assert.Equal(("Forward", "Right", "Midfielder"),
            (body.GetProperty("preferredPosition").GetString(), body.GetProperty("side").GetString(), body.GetProperty("secondaryPosition").GetString()));
        Assert.Equal(
            ["Pace", "Shooting", "Passing", "Technique", "Defending", "Frequency", "TeamHistory"],
            body.GetProperty("answers").EnumerateObject().Select(p => p.Name));
        Assert.Equal(4, body.GetProperty("answers").GetProperty("Shooting").GetInt32());

        Assert.Equal("Forvet · sağ", page.Find(".level-line").TextContent);
        Assert.Equal("İkinci mevki: orta saha", page.Find(".level-text .muted").TextContent);
        Assert.Equal(["×.25", "×.40", "×.10", "×.20", "×.05"], page.FindAll(".attribute-weight").Select(w => w.TextContent));
        Assert.Equal("Forvette şut ve hız ağır basar. Ağırlıklı ortalama 4,2 · düzeltme yok → 4", page.Find("#calculation").TextContent);
        Assert.Equal(("/search", "Maç bulmaya başla"), (page.Find("#done").GetAttribute("href"), page.Find("#done").TextContent));
    }

    [Fact]
    public void Goalkeeper_GetsANinthStep_AndNoSideQuestion()
    {
        Api.On(Route, HttpStatusCode.OK, PendingJson);
        var page = Open<Setup>("/me/setup");
        page.WaitForElement("[data-position='Goalkeeper']");

        page.Find("[data-position='Goalkeeper']").Click();

        Assert.Equal("1 / 9", page.Find("#progress").TextContent);
        Assert.Empty(page.FindAll("#side"));
        Assert.Empty(page.FindAll("[data-secondary='Goalkeeper']")); // ikinci hat birinciyle aynı olamaz
    }

    [Fact]
    public void BackKeepsTheAnswer()
    {
        Api.On(Route, HttpStatusCode.OK, PendingJson);
        var page = Open<Setup>("/me/setup");
        page.WaitForElement("#next");
        page.Find("#next").Click();
        Answer(page, 4);

        page.Find("#back").Click();

        Assert.Equal("2 / 8", page.Find("#progress").TextContent);
        Assert.Equal("true", page.Find(".option[data-answer='4']").GetAttribute("aria-checked"));
    }

    [Fact]
    public void AnsweringAgainFromTheProfile_StartsFilled_AndReturnsToTheProfile()
    {
        Api.On(Route, HttpStatusCode.OK, ResultJson);
        var page = Open<Setup>("/me/setup?from=profile");

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("[data-side='Right']").GetAttribute("aria-pressed")));
        Assert.Equal("/me", page.Find("a.back").GetAttribute("href"));
        page.Find("#next").Click();
        Assert.Equal("true", page.Find(".option[data-answer='3']").GetAttribute("aria-checked"));
        Assert.Null(page.Find("#next").GetAttribute("disabled"));
    }

    [Fact]
    public void FromARegistrationLink_TheLastButtonGoesThere()
    {
        Api.On(Route, HttpStatusCode.OK, ResultJson);
        Api.On(PutRoute, HttpStatusCode.OK, ResultJson);
        var page = Open<Setup>("/me/setup?returnUrl=%2Fmatches%2F7");
        page.WaitForElement("#next");
        Assert.Equal("/matches/7", page.Find("a.back").GetAttribute("href")); // "Şimdi değil" de oraya

        for (var i = 0; i < 7; i++)
        {
            page.Find("#next").Click();
        }

        page.Find("#submit").Click();

        page.WaitForAssertion(() => Assert.Equal("/matches/7", page.Find("#done").GetAttribute("href")));
    }

    [Fact]
    public void ServerRejection_StaysOnTheLastStep_WithAMessage()
    {
        Api.On(Route, HttpStatusCode.OK, ResultJson);
        Api.On(PutRoute, () => FakeApiProblem());
        var page = Open<Setup>("/me/setup");
        page.WaitForElement("#next");
        for (var i = 0; i < 7; i++)
        {
            page.Find("#next").Click();
        }

        page.Find("#submit").Click();

        page.WaitForAssertion(() => Assert.StartsWith("Seviyen hesaplanamadı.", page.Find("[role=alert]").TextContent));
        Assert.Equal("8 / 8", page.Find("#progress").TextContent);
    }

    [Fact]
    public void Admin_WithoutAProfile_IsTold()
    {
        Api.On(Route, () => TestDoubles.FakeApi.Problem(HttpStatusCode.Forbidden, "profile.required"));

        var page = Open<Setup>("/me/setup");

        page.WaitForAssertion(() => Assert.Equal("Bu hesabın oyuncu profili yok.", page.Find("[role=alert]").TextContent));
    }

    private static HttpResponseMessage FakeApiProblem() =>
        TestDoubles.FakeApi.Problem(HttpStatusCode.BadRequest, "assessment.missing_answer");
}
