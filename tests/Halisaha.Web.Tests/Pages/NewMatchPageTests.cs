using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Maç aç (Dilim 13, karar 4A): profilden seçili ilçe, o ilçenin sahaları, gönderme ve sunucu reddi.</summary>
public sealed class NewMatchPageTests : PageTestContext
{
    private static readonly Guid CreatedId = Guid.Parse("9e3f4051-6c7d-4e8f-a091-2c3d4e5f6071");

    private const string MeJson = """
        {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"ahmet@example.com","firstName":"Ahmet","lastName":"Kaya",
         "phoneNumber":null,"isAdmin":false,
         "profile":{"preferredPosition":"Forward","skillLevel":3,"district":{"id":439,"name":"Kadıköy"},
                    "province":{"id":34,"name":"İstanbul"},"playerCode":"HS-7K3M-Q9TR","rating":null,"reliability":null}}
        """;

    public NewMatchPageTests()
    {
        SignIn();
        Api.On("GET api/me", HttpStatusCode.OK, MeJson);
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":6,"name":"Ankara"},{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"},{"id":440,"name":"Üsküdar"}]""");
        Api.On("GET api/venues", HttpStatusCode.OK, """[{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1"},{"id":8,"name":"Moda Spor Tesisi","address":"Caferağa"}]""");
        Api.On("POST api/matches", HttpStatusCode.Created, $$"""{"id":"{{CreatedId}}"}""");
    }

    [Fact]
    public void OpensWithTheProfileDistrict_AndItsVenues()
    {
        var page = Open<NewMatch>("/matches/new");

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".venue").Count));
        Assert.Equal("34", page.Find("#province").GetAttribute("value"));
        Assert.Equal("439", page.Find("#district").GetAttribute("value"));
        Assert.Contains("/api/venues?districtId=439", Api.Urls);
        Assert.Equal(["Arena Halısaha", "Moda Spor Tesisi"], page.FindAll(".venue-name").Select(v => v.TextContent));
        Assert.Equal(("2026-12-04", "2027-01-03"), (page.Find("#date").GetAttribute("min"), page.Find("#date").GetAttribute("max")));
    }

    [Fact]
    public void ChangingTheDistrict_LoadsThatDistrictsVenues()
    {
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".venue");
        Api.On("GET api/venues", HttpStatusCode.OK, "[]");

        page.Find("#district").Change("440");

        page.WaitForAssertion(() => Assert.Equal("Bu ilçede kayıtlı saha yok. Başka bir ilçe seç ya da sahanı öner.", page.Find(".venues .muted").TextContent));
        Assert.Contains("/api/venues?districtId=440", Api.Urls);
    }

    [Fact]
    public void TheDayLimits_AreTheUsersDays() // 00:30 İstanbul'da UTC hâlâ dün
    {
        Clock.Now = new DateTimeOffset(2026, 12, 4, 21, 30, 0, TimeSpan.Zero);

        var page = Open<NewMatch>("/matches/new");

        page.WaitForElement("#date");
        Assert.Equal(("2026-12-05", "2027-01-04"), (page.Find("#date").GetAttribute("min"), page.Find("#date").GetAttribute("max")));
    }

    [Fact]
    public void ALateVenueList_ForTheOldDistrict_IsNotShown()
    {
        var slow = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync("GET api/venues", () => slow.Task);
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement("#district");

        Api.On("GET api/venues", HttpStatusCode.OK, """[{"id":9,"name":"Üsküdar Saha","address":"Altunizade"}]""");
        page.Find("#district").Change("440");
        page.WaitForAssertion(() => Assert.Equal(["Üsküdar Saha"], page.FindAll(".venue-name").Select(v => v.TextContent)));

        var renders = page.RenderCount;
        slow.SetResult(FakeApi.Json(HttpStatusCode.OK, """[{"id":7,"name":"Arena Halısaha","address":"Moda"}]"""));
        page.WaitForAssertion(() => Assert.True(page.RenderCount > renders));

        Assert.Equal(["Üsküdar Saha"], page.FindAll(".venue-name").Select(v => v.TextContent));
    }

    [Fact]
    public void AValidForm_IsSent_AndOpensTheNewMatch()
    {
        var page = Fill();

        page.Find("#price").Change("350");
        page.Find("#weekly").Change(true);

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal($"/matches/{CreatedId}", CurrentPath));
        using var body = JsonDocument.Parse(Api.Requests.Single(r => r.Route == "POST api/matches").Body!);
        Assert.Equal(7, body.RootElement.GetProperty("venueId").GetInt32());
        Assert.Equal("2026-12-05T20:00:00+03:00", body.RootElement.GetProperty("startsAt").GetString());
        Assert.Equal("WithOpponent", body.RootElement.GetProperty("type").GetString());
        Assert.Equal((5, 3), (body.RootElement.GetProperty("teamSize").GetInt32(), body.RootElement.GetProperty("externalPlayerCount").GetInt32()));
        Assert.Equal(350, body.RootElement.GetProperty("pricePerPlayer").GetInt32()); // Dilim 34
        Assert.True(body.RootElement.GetProperty("repeatsWeekly").GetBoolean()); // Dilim 35
        Assert.Equal("Kramponsuz gelmeyin.", body.RootElement.GetProperty("description").GetString());
    }

    [Fact]
    public void TeamSize_SaysHowManyThePlatformFills_ForEachType()
    {
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".venue");

        Assert.Equal("7", page.Find("#team-size").GetAttribute("value"));
        Assert.Equal("7'ye 7", page.Find("#team-size option[value='7']").TextContent);
        Assert.Equal("İki takım da platformdan: toplam 14 kişilik kadro.", page.Find("[data-size-hint]").TextContent);

        page.FindAll(".types input")[1].Change("on");

        Assert.Equal("Rakip takım kendi gelir: platformdan yalnızca senin 7 kişilik takımın dolar.", page.Find("[data-size-hint]").TextContent);
    }

    [Fact]
    public void AnIncompleteForm_IsNotSent_AndEachFieldSaysWhatIsMissing()
    {
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".venue");

        page.Find("form").Submit();

        Assert.Equal(["Bir saha seç.", "Gün seç.", "Saat seç."], page.FindAll(".field-error").Select(e => e.TextContent));
        Assert.DoesNotContain("POST api/matches", Api.Routes);
        Assert.Equal("true", page.Find("#time").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void TheServersRejection_LandsUnderTheField()
    {
        Api.On("POST api/matches", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.venue_inactive"));
        var page = Fill();

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Bu saha artık maç açmaya kapalı. Başka saha seç.", page.Find("#venue-error").TextContent));
        Assert.Equal("/matches/new", CurrentPath);
    }

    [Fact]
    public void Guests_AreSentWithTheirNamesAndPositions() // Dilim 17
    {
        Api.On("POST api/matches", HttpStatusCode.Created, """{"id":"7a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"}""");
        var page = Fill();
        page.Find("#guest-0").Input("Eren Erkul");
        page.FindAll("[data-guest='0'] [data-position='Goalkeeper']")[0].Click();

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("POST api/matches", Api.Routes));
        using var body = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == "POST api/matches").Body!);
        var guests = body.RootElement.GetProperty("guests").EnumerateArray().ToList();
        Assert.Equal(3, guests.Count);
        Assert.Equal(("Eren Erkul", "Goalkeeper"), (guests[0].GetProperty("name").GetString(), guests[0].GetProperty("position").GetString()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, guests[1].GetProperty("name").ValueKind);
    }

    [Fact]
    public void ABadGuestName_StopsTheForm()
    {
        var page = Fill();
        page.Find("#guest-1").Input("Eren 2");

        page.Find("form").Submit();

        Assert.Contains("adını kontrol et", page.Find("#external-error").TextContent);
        Assert.DoesNotContain("POST api/matches", Api.Routes);
    }

    [Fact]
    public void Offline_SaysSoAboveTheForm()
    {
        var page = Fill();
        Api.Offline = true;

        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.StartsWith("Sunucuya ulaşılamadı", page.Find("form .form-error").TextContent));
    }

    [Fact]
    public void WhileSending_TheButtonIsDisabled_AndASecondSubmitSendsNothing()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync("POST api/matches", () => answer.Task);
        var page = Fill();

        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.True(page.Find("button[type=submit]").HasAttribute("disabled")));
        page.Find("form").Submit();

        answer.SetResult(FakeApi.Json(HttpStatusCode.Created, $$"""{"id":"{{CreatedId}}"}"""));
        page.WaitForAssertion(() => Assert.Equal($"/matches/{CreatedId}", CurrentPath));
        Assert.Single(Api.Routes, r => r == "POST api/matches"); // çift tıklama iki maç açmaz
    }

    [Fact]
    public void WithoutAProfile_ThereIsNoForm()
    {
        Api.On("GET api/me", HttpStatusCode.OK, """
            {"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","email":"a@example.com","firstName":"Ada","lastName":"Y",
             "phoneNumber":null,"isAdmin":true,"profile":null}
            """);

        var page = Open<NewMatch>("/matches/new");

        page.WaitForAssertion(() => Assert.Equal("Admin hesabının oyuncu profili yok.", page.Find(".empty-title").TextContent));
        Assert.Equal("Maç açmak için oyuncu hesabınla giriş yap.", page.Find(".empty-state .muted").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    private IRenderedComponent<NewMatch> Fill()
    {
        var page = Open<NewMatch>("/matches/new");
        page.WaitForElement(".venue");
        page.FindAll(".venue input")[0].Change("7");
        page.Find("#date").Change("2026-12-05");
        page.Find("#time").Change("20:00");
        page.FindAll(".types input")[1].Change("on");
        page.Find("#team-size").Change("5");
        for (var i = 0; i < 3; i++)
        {
            page.Find("[data-guest-plus]").Click();
        }

        page.Find("#description").Input("Kramponsuz gelmeyin.");
        return page;
    }
}
