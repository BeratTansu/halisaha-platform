using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Device;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Ara (Dilim 13, karar 1A): profil ilçesiyle açılır, konum yalnızca "Yakınımda" ile istenir; boş, hata, yükleniyor,
/// daha fazla, ilçe değiştirme ve rozet (2B).
/// </summary>
public sealed class SearchPageTests : PageTestContext
{
    private const string Search = "POST api/matches/search";
    private const string Suggestions = "GET api/me/match-suggestions";

    private const string MeJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"mert@example.com","firstName":"Mert","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":439,"name":"Kadıköy"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"HS-7K3M-Q9TR","rating":null,"reliability":null}}
        """;

    private const string AdminJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"admin@example.com","firstName":"Ada","lastName":"Yönetici",
         "phoneNumber":null,"isAdmin":true,"profile":null}
        """;

    public SearchPageTests()
    {
        SignIn();
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
    }

    [Fact]
    public void OpensWithTheProfileDistrict_WithoutAskingForTheLocation()
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena Halısaha", missing: 3, status: null)));

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".match-card")));
        Assert.Equal("{\"page\":1}", Body()); // boş bölge: sunucu profil ilçesine bakar
        Assert.Equal("İlçem: Kadıköy", Pressed(page));
        Assert.Empty(JSInterop.Invocations); // izin penceresi yok
        Assert.Equal("En erken üstte", page.Find(".list-note").TextContent);
    }

    [Fact]
    public void WhileTheAnswerIsOnTheWay_ShowsTheSkeleton()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync(Search, () => answer.Task);

        var page = Open<Search>("/search");

        page.WaitForElement(".skeleton");
        answer.SetResult(FakeApi.Json(HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, null))));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".skeleton")));
        Assert.Single(page.FindAll(".match-card"));
    }

    [Fact]
    public void ALateAnswer_ForTheOldArea_DoesNotOverwriteTheNewList()
    {
        // İlçe araması yavaş; Mert beklemeden "Yakınımda"ya dokunur, yakındaki liste gelir; sonra eski cevap düşer.
        var slow = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync(Search, () => slow.Task);
        JSInterop.Setup<DeviceLocationResult>("halisahaLocation.current").SetResult(new DeviceLocationResult(true, 41, 29, null));
        var page = Open<Search>("/search");
        page.WaitForElement(".skeleton");

        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Yakındaki Saha", 3, null, distance: 0.8)));
        page.FindAll(".segment")[1].Click();
        page.WaitForAssertion(() => Assert.Equal("Yakındaki Saha · Kadıköy", page.Find(".where").TextContent));

        var renders = page.RenderCount;
        slow.SetResult(FakeApi.Json(HttpStatusCode.OK, PageJson(hasMore: false, Item("Eski Saha", 3, null), Item("Eski 2", 1, null))));

        // Eski isteğin işi bitince sayfa bir kez daha çizilir; ancak ondan sonra bakmak anlamlı (yoksa test erken geçer).
        page.WaitForAssertion(() => Assert.True(page.RenderCount > renders));
        Assert.Equal(["Yakındaki Saha · Kadıköy"], page.FindAll(".where").Select(w => w.TextContent));
    }

    [Fact]
    public void NoMatch_OffersToOpenOne()
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false));

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal("Yakında maç yok.", page.Find(".empty-title").TextContent));
        Assert.Equal(("/matches/new", "Sen aç?"), (page.Find(".empty-state a").GetAttribute("href"), page.Find(".empty-state a").TextContent));
    }

    [Fact]
    public void AnError_ShowsTheBox_AndRetryingSearchesAgain()
    {
        Api.On(Search, () => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var page = Open<Search>("/search");
        page.WaitForElement(".error-box");

        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, null)));
        page.Find(".error-box button").Click();

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".match-card")));
        Assert.Equal(2, Api.Routes.Count(r => r == Search));
    }

    [Fact]
    public void Offline_SaysTheServerCannotBeReached()
    {
        Api.Offline = true;

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı", page.Find(".error-box p").TextContent));
    }

    [Fact]
    public void Near_SendsTheLocationInTheBody_NeverInTheAddress()
    {
        JSInterop.Setup<DeviceLocationResult>("halisahaLocation.current")
            .SetResult(new DeviceLocationResult(true, 40.9876, 29.0321, null));
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, null, distance: 1.1)));

        var page = Open<Search>("/search?near=true");

        page.WaitForAssertion(() => Assert.Single(page.FindAll(".match-card")));
        using var body = JsonDocument.Parse(Body());
        Assert.Equal((40.9876, 29.0321), (body.RootElement.GetProperty("latitude").GetDouble(), body.RootElement.GetProperty("longitude").GetDouble()));
        Assert.False(body.RootElement.TryGetProperty("districtId", out _));
        Assert.False(body.RootElement.TryGetProperty("radiusKm", out _)); // sunucunun varsayılanı: 10 km
        Assert.DoesNotContain("40.98", CurrentPath);
        Assert.Equal("Yakınımda", Pressed(page));
        Assert.Equal(" · 1,1 km", page.Find("[data-distance]").TextContent);
    }

    [Fact]
    public void TappingNear_GoesToTheNearAddress()
    {
        JSInterop.Setup<DeviceLocationResult>("halisahaLocation.current").SetResult(new DeviceLocationResult(true, 41, 29, null));
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false));
        var page = Open<Search>("/search");
        page.WaitForElement(".empty-state");

        Assert.Empty(JSInterop.Invocations);

        page.FindAll(".segment")[1].Click();

        Assert.Equal("/search?near=true", CurrentPath);
        page.WaitForAssertion(() => Assert.Single(JSInterop.Invocations)); // konum ancak dokununca istendi
    }

    [Theory]
    [InlineData("denied", "Konum izni verilmedi. İlçende arıyorum.")]
    [InlineData("timeout", "Konum alınamadı. İlçende arıyorum.")]
    public void WithoutALocation_StaysInTheDistrict_AndSaysWhy(string reason, string notice)
    {
        JSInterop.Setup<DeviceLocationResult>("halisahaLocation.current").SetResult(new DeviceLocationResult(false, 0, 0, reason));
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, null)));

        var page = Open<Search>("/search?near=true");

        page.WaitForAssertion(() => Assert.Equal(notice, page.Find(".notice").TextContent));
        Assert.Equal("{\"page\":1}", Body());
        Assert.Equal("İlçem: Kadıköy", Pressed(page));
    }

    [Fact]
    public void More_AsksForTheNextPage_AndAppends_UntilThereIsNoMore()
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: true, Item("Arena", 3, null)));
        var page = Open<Search>("/search");
        page.WaitForElement(".match-card");

        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Moda", 1, null)));
        page.Find("button.wide").Click();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".match-card").Count));
        Assert.Equal("{\"page\":2}", Body());
        Assert.Empty(page.FindAll("button.wide"));
    }

    [Fact]
    public void ChoosingADistrict_PutsItInTheAddress_AndSearchesThere()
    {
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":440,"name":"Üsküdar"}]""");
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false));
        var page = Open<Search>("/search");
        page.WaitForElement(".empty-state");

        page.Find(".link-button").Click();
        page.WaitForElement("#province option[value='34']");
        page.Find("#province").Change("34");
        page.WaitForElement("#district option[value='440']");
        page.Find("#district").Change("440");

        Assert.Equal("/search?district=440&name=%C3%9Csk%C3%BCdar", CurrentPath);
        page.WaitForAssertion(() => Assert.Equal("{\"page\":1,\"districtId\":440}", Body()));
        Assert.Equal("İlçe: Üsküdar", Pressed(page));
    }

    [Fact]
    public void WithoutAProfile_AsksForADistrict_InsteadOfSearching()
    {
        Api.On("GET api/me", HttpStatusCode.OK, AdminJson);
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal("Aramak için bir ilçe seç.", page.Find(".empty-title").TextContent));
        Assert.DoesNotContain(Search, Api.Routes);
        Assert.NotNull(page.Find("#province"));
    }

    [Fact]
    public void MyStatus_IsShownOnTheCard() // karar 2B
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, "Organizer"), Item("Moda", 1, "Applicant")));

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".match-card").Count));
        Assert.Equal(["Senin maçın", "Başvurdun"], page.FindAll(".match-card").Select(c => c.QuerySelectorAll(".badge")[1].TextContent));
    }

    [Fact]
    public void Suggestions_AreAStripAboveTheList_WithTheirReasons() // Dilim 20, 20-V A
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, null)));
        Api.On(Suggestions, HttpStatusCode.OK, $$"""
            [{"match":{{Item("Moda Halısaha", 1, null)}},"reasons":["GoalkeeperNeeded","SimilarLevel"]},
             {"match":{{Item("Göztepe Arena", 5, null)}},"reasons":["UsualTime"]}]
            """);

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".suggestion-card").Count));
        Assert.Equal("Sana uygun · 2", page.Find(".suggestions h2").TextContent);
        var first = page.FindAll(".suggestion-card")[0];
        Assert.Equal("Moda Halısaha · Kadıköy", first.QuerySelector(".where")!.TextContent);
        Assert.Equal("1 kişi eksik", first.QuerySelector(".suggestion-missing")!.TextContent);
        Assert.Equal(["Kaleci lazım", "Seviyene yakın"], first.QuerySelectorAll(".badge").Select(b => b.TextContent));
        Assert.EndsWith("?from=suggestion", first.GetAttribute("href"));
        Assert.EndsWith("?from=search", page.Find(".match-card").GetAttribute("href"));
        // Altındaki liste aynen: öneri kartı arama kartı sayılmaz.
        Assert.Single(page.FindAll(".match-card"));
        Assert.Single(Api.Routes, r => r == Suggestions);
    }

    /// <summary>Dilim 34: ücret yazıldıysa kartta ve öneride; yazılmadıysa hiçbir şey yazmaz ("ücretsiz" değil).</summary>
    [Fact]
    public void ThePrice_IsOnTheCards_OnlyWhenItWasWritten()
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Priced(Item("Arena", 3, null), 350), Item("Moda", 2, null)));
        Api.On(Suggestions, HttpStatusCode.OK, $$"""[{"match":{{Priced(Item("Göztepe", 1, null), 1250)}},"reasons":[]}]""");

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".match-card").Count));
        Assert.Equal(" · Kişi başı 350 TL", page.FindAll(".match-card")[0].QuerySelector("[data-price]")!.TextContent);
        Assert.Null(page.FindAll(".match-card")[1].QuerySelector("[data-price]"));
        page.WaitForAssertion(() => Assert.Equal("1 kişi eksik · Kişi başı 1.250 TL", page.Find(".suggestion-missing").TextContent));
    }

    private static string Priced(string item, int lira) => item.TrimEnd()[..^1] + $",\"pricePerPlayer\":{lira}}}";

    [Fact]
    public void NoSuggestions_OrAnError_ShowsNoStrip_AndTheListStillWorks()
    {
        Api.On(Search, HttpStatusCode.OK, PageJson(hasMore: false, Item("Arena", 3, null)));
        Api.On(Suggestions, HttpStatusCode.OK, "[]");
        var empty = Open<Search>("/search");
        empty.WaitForAssertion(() => Assert.Single(empty.FindAll(".match-card")));
        Assert.Empty(empty.FindAll(".suggestions"));

        Api.On(Suggestions, () => FakeApi.Problem(HttpStatusCode.InternalServerError, "system.unexpected"));
        var broken = Open<Search>("/search");
        broken.WaitForAssertion(() => Assert.Single(broken.FindAll(".match-card")));
        Assert.Empty(broken.FindAll(".suggestions"));
        Assert.Empty(broken.FindAll(".error-box"));
    }

    [Fact]
    public void WithoutAProfile_NoSuggestionsAreAskedFor()
    {
        Api.On("GET api/me", HttpStatusCode.OK, AdminJson);
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");

        var page = Open<Search>("/search");

        page.WaitForElement(".empty-title");
        Assert.DoesNotContain(Suggestions, Api.Routes);
    }

    // ---- gün çipleri (Dilim 34); saat: 4 Aralık 2026 Cuma ----

    private const string Days = """
        [{"date":"2026-12-04","matches":3,"missingPlayers":7},{"date":"2026-12-05","matches":5,"missingPlayers":20},
         {"date":"2026-12-07","matches":1,"missingPlayers":2}]
        """;

    [Fact]
    public void DayChips_SayHowManyMatchesEachDayHas_AndTheCardSaysTodaysNeed()
    {
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, Days, "null", Item("Arena", 3, null)));

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal(["Hepsi", "Bugün 3 maç", "Yarın 5 maç", "Pzt 1 maç"], Chips(page)));
        Assert.Equal("Hepsi", PressedChip(page));
        Assert.StartsWith("Bugün 3 maça 7 kişi lazım", page.Find(".today-card").TextContent.Trim());
    }

    [Fact]
    public void ChoosingADay_FiltersTheList_StaysInTheAddress_AndTappingItAgainShowsAll()
    {
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, Days, "null", Item("Arena", 3, null)));
        var page = Open<Search>("/search?district=440&name=Üsküdar");
        page.WaitForElement(".day-chip");

        page.FindAll(".day-chip")[2].Click();

        page.WaitForAssertion(() => Assert.Equal("{\"page\":1,\"districtId\":440,\"day\":\"2026-12-05\"}", Body()));
        Assert.EndsWith("&day=2026-12-05", CurrentPath);
        page.WaitForAssertion(() => Assert.StartsWith("Yarın", PressedChip(page)));
        Assert.Empty(page.FindAll(".today-card")); // gün seçildi, kart işini bitirdi

        page.FindAll(".day-chip")[2].Click();

        page.WaitForAssertion(() => Assert.Equal("{\"page\":1,\"districtId\":440}", Body()));
        page.WaitForAssertion(() => Assert.Equal("Hepsi", PressedChip(page)));
    }

    [Fact]
    public void TheTodayCard_ChoosesToday_AndLoadMoreKeepsTheDay()
    {
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: true, Days, "null", Item("Arena", 3, null)));
        var page = Open<Search>("/search");
        page.WaitForElement(".today-card").Click();
        page.WaitForAssertion(() => Assert.Equal("{\"page\":1,\"day\":\"2026-12-04\"}", Body()));

        page.WaitForElement(".wide").Click();

        page.WaitForAssertion(() => Assert.Equal("{\"page\":2,\"day\":\"2026-12-04\"}", Body()));
    }

    [Fact]
    public void ChoosingADay_NearMe_DoesNotAskForTheLocationAgain_ButSwitchingTheAreaKeepsTheDay()
    {
        JSInterop.Setup<DeviceLocationResult>("halisahaLocation.current").SetResult(new DeviceLocationResult(true, 41, 29, null));
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, Days, "null", Item("Arena", 3, null, distance: 1)));
        var page = Open<Search>("/search?near=true");
        page.WaitForElement(".day-chip");

        page.FindAll(".day-chip")[1].Click();

        page.WaitForAssertion(() => Assert.Contains("\"day\":\"2026-12-04\"", Body()));
        Assert.Contains("\"latitude\":41", Body());
        Assert.Single(JSInterop.Invocations);

        page.FindAll(".segment")[0].Click();
        page.WaitForAssertion(() => Assert.Equal("{\"page\":1,\"day\":\"2026-12-04\"}", Body()));
        Assert.Equal("/search?day=2026-12-04", CurrentPath);
    }

    [Theory]
    [InlineData("2026-12-03")] // dün: kaydedilmiş adres ya da açık unutulmuş sekme
    [InlineData("yarin")]
    public void AnOldOrBrokenDayInTheAddress_ShowsAll(string day)
    {
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, Days, "null", Item("Arena", 3, null)));

        var page = Open<Search>($"/search?day={day}");

        page.WaitForElement(".match-card");
        Assert.Equal("{\"page\":1}", Body());
        Assert.Equal("Hepsi", PressedChip(page));
    }

    [Fact]
    public void AChosenDayWithoutMatches_KeepsItsChip_AndSaysSo()
    {
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, Days, "null"));

        var page = Open<Search>("/search?day=2026-12-06");

        page.WaitForAssertion(() => Assert.Equal("O gün maç yok.", page.Find(".empty-title").TextContent));
        Assert.Equal("Paz 0 maç", PressedChip(page));
        Assert.Equal(["Hepsi", "Bugün 3 maç", "Yarın 5 maç", "Paz 0 maç", "Pzt 1 maç"], Chips(page));
    }

    [Fact]
    public void WithoutAnyMatch_ThereAreNoChips()
    {
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, "[]", "null"));

        var page = Open<Search>("/search");

        page.WaitForElement(".empty-title");
        Assert.Empty(page.FindAll(".day-chip"));
        Assert.Empty(page.FindAll(".today-card"));
    }

    // ---- yakın ilçeler (Dilim 34) ----

    [Theory]
    [InlineData("Near", "Yakın ilçelerden")]
    [InlineData("Province", "İlin öteki ilçelerinden")]
    public void Neighbours_AreUnderTheirOwnHeading_BelowTheDistrictsList(string scope, string heading)
    {
        var nearby = $$"""{"scope":"{{scope}}","items":[{{Item("Üsküdar Arena", 2, null)}}]}""";
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, Days, nearby, Item("Arena", 3, null)));

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal(heading, page.Find(".nearby h2").TextContent));
        Assert.Equal(["Arena · Kadıköy", "Üsküdar Arena · Kadıköy"], page.FindAll(".match-card .where").Select(w => w.TextContent));
        Assert.EndsWith("?from=search", page.Find(".nearby .match-card").GetAttribute("href"));
    }

    [Fact]
    public void OnlyNeighbours_AShortLineReplacesTheBigEmptyBox()
    {
        var nearby = $$"""{"scope":"Near","items":[{{Item("Üsküdar Arena", 2, null)}}]}""";
        Api.On(Search, HttpStatusCode.OK, FirstPageJson(hasMore: false, "[]", nearby));

        var page = Open<Search>("/search");

        page.WaitForAssertion(() => Assert.Equal("Bu ilçede katılabileceğin maç yok.", page.Find(".list-note").TextContent));
        Assert.Empty(page.FindAll(".empty-title"));
        Assert.Single(page.FindAll(".nearby .match-card"));
    }

    private static string[] Chips(IRenderedComponent<Search> page) => [.. page.FindAll(".day-chip").Select(Label)];

    private static string PressedChip(IRenderedComponent<Search> page) =>
        Label(page.FindAll(".day-chip").Single(c => c.GetAttribute("aria-pressed") == "true"));

    private static string Label(AngleSharp.Dom.IElement chip) =>
        string.Join(' ', chip.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string FirstPageJson(bool hasMore, string days, string nearby, params string[] items) =>
        PageJson(hasMore, items).TrimEnd()[..^1] + $",\"days\":{days},\"nearby\":{nearby}}}";

    private string Body() => Api.Requests.Last(r => r.Route == Search).Body!;

    private static string Pressed(IRenderedComponent<Search> page) =>
        page.FindAll(".segment").Single(s => s.GetAttribute("aria-pressed") == "true").TextContent.Trim();

    private static string Item(string venue, int missing, string? status, double? distance = null) => $$"""
        {"id":"{{Guid.NewGuid()}}","type":"Mixed","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,"teamSize":7,"missingPlayers":{{missing}},
         "venue":{"id":7,"name":"{{venue}}","district":"Kadıköy"},
         "distanceKm":{{(distance is { } d ? d.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null")}},
         "myStatus":{{(status is null ? "null" : $"\"{status}\"")}}}
        """;

    private static string PageJson(bool hasMore, params string[] items) =>
        $$"""{"items":[{{string.Join(",", items)}}],"page":1,"pageSize":20,"hasMore":{{(hasMore ? "true" : "false")}}}""";
}
