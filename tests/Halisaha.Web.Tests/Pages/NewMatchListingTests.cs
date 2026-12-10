using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Dilim 19 (19-V A): Maç aç'ın üstündeki ilan kartı. Form yerinde dolar, her alan ilandan kanıtını ya da "Seç"i gösterir; saha
/// başka ilçedeyse o ilçe yüklenip seçilir; model yoksa yalnızca bir cümle, form olduğu gibi kalır. Maç yine "Maçı aç" ile açılır.
/// </summary>
public sealed class NewMatchListingTests : PageTestContext
{
    private const string Listing = "Yarın 21:00 Moda Spor Tesisi'nde 7'ye 7 karma, 3 kişi eksik. Ara 0532 123 45 67";
    private const string CleanListing = "Yarın 21:00 Moda Spor Tesisi'nde 7'ye 7 karma, 3 kişi eksik. Ara";

    private const string MeJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ahmet@example.com","firstName":"Ahmet","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":439,"name":"Kadıköy"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"HS-7K3M-Q9TR","rating":null,"reliability":null}}
        """;

    private const string FullSuggestion = """
        {"venue":{"id":8,"name":"Moda Spor Tesisi","districtId":439,"provinceId":34,"evidence":"Moda Spor Tesisi'nde"},
         "date":{"value":"2026-12-05","evidence":"Yarın"},
         "time":{"value":"21:00","evidence":"21:00"},
         "type":{"value":"Mixed","evidence":"karma"},
         "teamSize":{"value":7,"evidence":"7'ye 7"},
         "guests":{"count":10,"evidence":"3 kişi eksik","missing":3},
         "description":"Yarın 21:00 Moda Spor Tesisi'nde 7'ye 7 karma, 3 kişi eksik. Ara"}
        """;

    public NewMatchListingTests()
    {
        SignIn();
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":6,"name":"Ankara"},{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"},{"id":440,"name":"Üsküdar"}]""");
        Api.On("GET api/venues", HttpStatusCode.OK, """[{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1"},{"id":8,"name":"Moda Spor Tesisi","address":"Caferağa"}]""");
        Api.On("POST api/matches", HttpStatusCode.Created, """{"id":"9e3f4051-6c7d-4e8f-a091-2c3d4e5f6071"}""");
    }

    [Fact]
    public void TheCard_SaysWhereTheTextGoes_AndWaitsForText()
    {
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".listing-card");

        Assert.Contains("yurt dışındaki bir yapay zekâ hizmetine", page.Find(".listing-card .hint").TextContent, StringComparison.Ordinal);
        Assert.Contains("İsim yazma", page.Find(".listing-card .hint").TextContent, StringComparison.Ordinal);
        Assert.True(page.Find(".listing-card button").HasAttribute("disabled"));
        Assert.Empty(page.FindAll(".from-listing")); // çözülmeden etiket yok
    }

    [Fact]
    public void AParsedListing_FillsTheForm_WithEvidence_AndTheMatchOpensWithThoseValues()
    {
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, FullSuggestion);
        var page = ParseOnPage(Listing);

        page.WaitForAssertion(() => Assert.Equal("6 alanı doldurdum. Kontrol et, sonra aç.", page.Find(".listing-summary").TextContent));
        using (var sent = JsonDocument.Parse(Api.Requests.Single(r => r.Route == "POST api/matches/parse-listing").Body!))
        {
            Assert.Equal(Listing, sent.RootElement.GetProperty("text").GetString());
        }

        Assert.Equal("2026-12-05", page.Find("#date").GetAttribute("value"));
        Assert.Equal("21:00", page.Find("#time").GetAttribute("value"));
        Assert.Equal("7", page.Find("#team-size").GetAttribute("value"));
        Assert.Contains("chosen", page.FindAll(".venue")[1].ClassList);
        Assert.Equal(CleanListing, page.Find("#description").GetAttribute("value")); // sunucunun numarasız önerisi, ham metin değil
        Assert.Equal("«Yarın»", Evidence(page, "date"));
        Assert.Equal("«Moda Spor Tesisi'nde»", Evidence(page, "venue"));
        Assert.Equal("«3 kişi eksik» → sen + 10", Evidence(page, "guests"));
        Assert.Empty(page.FindAll(".from-listing .badge-amber"));

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("POST api/matches", Api.Routes));
        using var body = JsonDocument.Parse(Api.Requests.Single(r => r.Route == "POST api/matches").Body!);
        var root = body.RootElement;
        Assert.Equal(8, root.GetProperty("venueId").GetInt32());
        Assert.Equal("2026-12-05T21:00:00+03:00", root.GetProperty("startsAt").GetString());
        Assert.Equal("Mixed", root.GetProperty("type").GetString());
        Assert.Equal((7, 10), (root.GetProperty("teamSize").GetInt32(), root.GetProperty("externalPlayerCount").GetInt32()));
    }

    [Fact]
    public void AFieldThatWasNotFound_AsksTheOrganizerToPick()
    {
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, """
            {"venue":null,"date":{"value":"2026-12-05","evidence":"Yarın"},"time":null,"type":null,
             "teamSize":{"value":6,"evidence":"6'ya 6"},"guests":null}
            """);
        var page = ParseOnPage("Yarın akşam 6'ya 6");

        page.WaitForAssertion(() => Assert.Equal("2 alanı doldurdum, 4 alan sende. Kontrol et, sonra aç.", page.Find(".listing-summary").TextContent));
        Assert.Equal(["guests", "time", "type", "venue"], page.FindAll(".from-listing:has(.badge-amber)").Select(e => e.GetAttribute("data-field")!).Order());
        Assert.Equal("", page.Find("#time").GetAttribute("value"));
        Assert.Equal("6", page.Find("#team-size").GetAttribute("value"));
    }

    [Fact]
    public void AVenueInAnotherProvince_LoadsThatProvincesDistrictAndVenues_ThenSelectsIt()
    {
        Api.On("GET api/locations/provinces/6/districts", HttpStatusCode.OK, """[{"id":601,"name":"Çankaya"}]""");
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, """
            {"venue":{"id":31,"name":"Çankaya Arena","districtId":601,"provinceId":6,"evidence":"Çankaya Arena'da"},
             "date":null,"time":null,"type":null,"teamSize":null,"guests":null}
            """);
        Api.On("GET api/venues", () => Api.Urls[^1].EndsWith("=601", StringComparison.Ordinal)
            ? FakeApi.Json(HttpStatusCode.OK, """[{"id":31,"name":"Çankaya Arena","address":"Kızılay"}]""")
            : FakeApi.Json(HttpStatusCode.OK, """[{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1"}]"""));
        var page = ParseOnPage("Çankaya Arena'da maç");

        page.WaitForAssertion(() => Assert.Equal(["Çankaya Arena"], page.FindAll(".venue-name").Select(v => v.TextContent)));
        Assert.Equal(("6", "601"), (page.Find("#province").GetAttribute("value"), page.Find("#district").GetAttribute("value")));
        Assert.Contains("/api/venues?districtId=601", Api.Urls);
        page.WaitForAssertion(() => Assert.Contains("chosen", page.Find(".venue").ClassList));
        Assert.Equal("«Çankaya Arena'da»", Evidence(page, "venue"));
    }

    [Fact]
    public void AVenueThatIsNoLongerListed_IsNotSelected()
    {
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, """
            {"venue":{"id":99,"name":"Eski Saha","districtId":439,"provinceId":34,"evidence":"Eski Saha'da"},
             "date":null,"time":null,"type":null,"teamSize":null,"guests":null}
            """);
        var page = ParseOnPage("Eski Saha'da");

        page.WaitForElement(".listing-summary");
        Assert.Empty(page.FindAll(".venue.chosen"));
        Assert.Contains("venue", page.FindAll(".from-listing:has(.badge-amber)").Select(e => e.GetAttribute("data-field")));
    }

    [Fact]
    public void AVenueNameWeDoNotHave_IsNamed_UntilTheOrganizerPicksOne()
    {
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, """
            {"venue":null,"date":null,"time":null,"type":null,"teamSize":null,"guests":null,
             "description":"Kahraman Halısaha 7'ye 7","unmatchedVenue":"Kahraman Halısaha"}
            """);
        var page = ParseOnPage("Kahraman Halısaha 7'ye 7");

        page.WaitForAssertion(() => Assert.Equal(
            "İlanda «Kahraman Halısaha» yazıyor ama kayıtlı sahalarda bulamadım. İlçeyi seçip sahayı bul.",
            page.Find(".unmatched-venue").TextContent));

        page.FindAll(".venue input")[0].Change("7");

        Assert.Empty(page.FindAll(".unmatched-venue"));
    }

    [Fact]
    public void AFoundVenue_HasNoUnmatchedNote()
    {
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, FullSuggestion);
        var page = ParseOnPage(Listing);

        page.WaitForElement(".listing-summary");
        Assert.Empty(page.FindAll(".unmatched-venue"));
    }

    [Fact]
    public void ADescriptionAlreadyWritten_IsKept()
    {
        Api.On("POST api/matches/parse-listing", HttpStatusCode.OK, FullSuggestion);
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".venue");
        page.Find("#description").Input("Kramponsuz gelmeyin.");

        page.Find("#listing").Input(Listing);
        page.Find(".listing-card button").Click();

        page.WaitForElement(".listing-summary");
        Assert.Equal("Kramponsuz gelmeyin.", page.Find("#description").GetAttribute("value"));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, "ai.unavailable", "Şu an ilanı çözemedim. Formu elle doldur; ilanı açıklamaya yapıştırabilirsin.")]
    [InlineData(HttpStatusCode.TooManyRequests, "system.rate_limited", "Çok sık denedin. Bir dakika sonra tekrar dene.")]
    [InlineData(HttpStatusCode.BadRequest, "validation.failed", "İlan en fazla 500 karakter olabilir.")]
    public void WhenTheListingCannotBeRead_OneSentence_AndTheFormIsUntouched(HttpStatusCode status, string code, string text)
    {
        Api.On("POST api/matches/parse-listing", () => FakeApi.Problem(status, code));
        var page = ParseOnPage(Listing);

        page.WaitForAssertion(() => Assert.Equal(text, page.Find(".listing-card .form-error").TextContent));
        Assert.Empty(page.FindAll(".listing-summary"));
        Assert.Empty(page.FindAll(".from-listing"));
        Assert.Equal("", page.Find("#description").GetAttribute("value") ?? "");
        Assert.False(page.Find(".listing-card button").HasAttribute("disabled")); // tekrar denenebilir
    }

    [Fact]
    public void WhileReading_TheButtonWaits_AndASecondClickSendsNothing()
    {
        var slow = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync("POST api/matches/parse-listing", () => slow.Task);
        var page = ParseOnPage(Listing);

        page.WaitForAssertion(() => Assert.Equal("Okuyorum…", page.Find(".listing-card button").TextContent.Trim()));
        page.Find(".listing-card button").Click();
        slow.SetResult(FakeApi.Json(HttpStatusCode.OK, FullSuggestion));

        page.WaitForElement(".listing-summary");
        Assert.Single(Api.Requests, r => r.Route == "POST api/matches/parse-listing");
    }

    private IRenderedComponent<NewMatch> ParseOnPage(string text)
    {
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".venue");
        page.Find("#listing").Input(text);
        page.Find(".listing-card button").Click();
        return page;
    }

    private static string Evidence(IRenderedComponent<NewMatch> page, string field) =>
        page.Find($".from-listing[data-field='{field}'] .evidence").TextContent;
}
