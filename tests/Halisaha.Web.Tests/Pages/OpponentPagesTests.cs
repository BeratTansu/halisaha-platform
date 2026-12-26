using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Rakip bulma ekranları (Karar 42, Paket 2). Saat: Cuma 4 Aralık 2026, 15:00 İstanbul. Takımım Kartallar, rakip Bucak United.</summary>
public sealed class OpponentPagesTests : PageTestContext
{
    private const string Squad = "11111111-1111-4111-8111-111111111111";
    private const string Rival = "22222222-2222-4222-8222-222222222222";
    private const string Match = "7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string RivalMatch = "8c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f";
    private const string Ad = "a0000000-0000-4000-8000-000000000001";
    private const string Offer = "a0000000-0000-4000-8000-000000000002";
    private const string Ours = $$"""{"id":"{{Squad}}","name":"Kartallar","color":"Blue"}""";
    private const string Theirs = $$"""{"id":"{{Rival}}","name":"Bucak United","color":"Red"}""";
    private const string Record = """{"played":9,"won":5,"drawn":1,"lost":2}""";

    public OpponentPagesTests() => SignIn();

    private static HttpResponseMessage NoContent() => new(HttpStatusCode.NoContent);

    private string BodyOf(string route) => Api.Requests.Last(r => r.Route == route).Body!;

    private void Manage(string role = "Captain") => Api.On("GET api/me/squads", HttpStatusCode.OK,
        $$"""{"squads":[{"id":"{{Squad}}","name":"Kartallar","color":"Blue","districtName":"Kadıköy","tempo":"Balanced","myRole":"{{role}}","memberCount":8,"unansweredMatches":0}],"invitations":[]}""");

    // ---- Rakip bul ----

    private static readonly string Ads = $$"""
        [{"adId":"{{Ad}}","matchId":null,"squad":{{Theirs}},"districtName":"Kadıköy","day":"2026-12-10","slot":"Evening","startsAt":null,"venueName":null,"teamSize":7,"tempo":"Balanced","pricePerPlayer":null,"record":{{Record}},"isMine":false},
         {"adId":null,"matchId":"{{RivalMatch}}","squad":{"id":"{{Rival}}","name":"Kampüs Yıldız","color":"Orange"},"districtName":"Moda","day":null,"slot":null,"startsAt":"2026-12-06T17:00:00+00:00","venueName":"Moda Halısaha","teamSize":6,"tempo":null,"pricePerPlayer":200,"record":{"played":0,"won":0,"drawn":0,"lost":0},"isMine":false},
         {"adId":"{{Offer}}","matchId":null,"squad":{{Ours}},"districtName":"Kadıköy","day":"2026-12-10","slot":"Any","startsAt":null,"venueName":null,"teamSize":7,"tempo":"Casual","pricePerPlayer":null,"record":{{Record}},"isMine":true}]
        """;

    private IRenderedComponent<OpponentSearch> Search()
    {
        Api.On("GET api/opponents?districtId=439", HttpStatusCode.OK, Ads);
        Api.On("GET api/opponents", HttpStatusCode.OK, Ads);
        return Open<OpponentSearch>("/search/opponents?district=439");
    }

    [Fact]
    public void TheList_SaysWhoIsReadyAndWhoNeedsAVenue()
    {
        Manage();
        var page = Search();

        page.WaitForAssertion(() => Assert.Equal("3 takım rakip arıyor", page.Find("[data-count]").TextContent));
        var cards = page.FindAll("[data-ad]");
        Assert.Contains("9 maç, 5 galibiyet", cards[0].TextContent);
        Assert.Contains("Perşembe akşam", cards[0].TextContent);
        Assert.Contains("7'ye 7, sahası yok", cards[0].TextContent.Replace('’', '\''));
        Assert.Contains("Yeni takım", cards[1].TextContent);
        Assert.Contains("Moda Halısaha hazır", cards[1].TextContent);
        Assert.Equal(["Teklif et", "Varız"], page.FindAll("[data-offer]").Select(a => a.TextContent));
        Assert.Equal([$"/offers/new?adId={Ad}", $"/offers/new?matchId={RivalMatch}"], page.FindAll("[data-offer]").Select(a => a.GetAttribute("href")));
        Assert.Contains("Senin takımın", cards[2].TextContent);
    }

    [Fact]
    public void ADayAndATempo_OnlyFilterTheList_AndUntaggedOnesStayBelow()
    {
        Manage();
        var page = Search();
        page.WaitForElement("[data-day='2026-12-10']").Click();
        Assert.Equal(2, page.FindAll("[data-ad]").Count);
        page.Find("[data-day='2026-12-10']").Click();

        page.Find("[data-tempo='Balanced']").Click();
        Assert.Equal(["Bucak United", "Kampüs Yıldız"], page.FindAll("[data-ad] .answer-head strong").Select(s => s.TextContent));
        Assert.NotNull(page.Find("[data-untagged]"));
    }

    [Fact]
    public void WithoutATeamToManage_ThereIsNoOfferButton_ButTheWayToOne()
    {
        Manage("Player");
        var page = Search();

        page.WaitForElement("[data-ad]");
        Assert.Empty(page.FindAll("[data-offer]"));
        Assert.Equal("/teams/new", page.Find(".seek-card a").GetAttribute("href"));
    }

    // ---- Teklif ----

    private void Locations()
    {
        Api.On("GET api/locations/provinces", HttpStatusCode.OK, """[{"id":34,"name":"İstanbul"}]""");
        Api.On("GET api/locations/provinces/34/districts", HttpStatusCode.OK, """[{"id":439,"name":"Kadıköy"}]""");
        Api.On("GET api/venues", HttpStatusCode.OK, """[{"id":7,"name":"Arena Halısaha","address":"Moda Cd. 1"}]""");
    }

    private static string Target(string rest) => $$"""
        {"squad":{{Theirs}},"districtName":"Kadıköy","provinceId":34,"record":{{Record}},"memberCount":11,"commonPlayers":2,{{rest}}
        }
        """;

    private const string ForAd = "\"day\":\"2026-12-10\",\"slot\":\"Evening\",\"startsAt\":null,\"venueName\":null,\"teamSize\":7,\"tempo\":\"Balanced\",\"pricePerPlayer\":null";
    private const string ForMatch = "\"day\":null,\"slot\":null,\"startsAt\":\"2026-12-06T17:00:00+00:00\",\"venueName\":\"Moda Halısaha\",\"teamSize\":6,\"tempo\":null,\"pricePerPlayer\":200";

    [Fact]
    public void AnOffer_ForAnAd_NeedsAVenueAndATime()
    {
        Manage();
        Locations();
        Api.On($"GET api/squads/{Squad}/offer-target", HttpStatusCode.OK, Target(ForAd));
        Api.On($"POST api/squads/{Squad}/offers", HttpStatusCode.Created, $$"""{"id":"{{Offer}}"}""");
        var page = Open<OfferPage>($"/offers/new?adId={Ad}");

        page.WaitForAssertion(() => Assert.Contains("2 ortak oyuncunuz var", page.Find("[data-common]").TextContent));
        Assert.Contains("Perşembe akşam", page.Find("[data-wanted]").TextContent);
        Assert.Equal("2026-12-10", page.Find("#date").GetAttribute("value"));
        page.Find("form").Submit();
        Assert.Equal("Bir saha seç.", page.Find("#venue-error").TextContent);

        page.Find("#province").Change("34");
        page.Find("#district").Change("439");
        page.WaitForElement("#venue option[value='7']");
        page.Find("#venue").Change("7");
        page.Find("#time").Change("21:00");
        page.Find("#price").Change("300");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.EndsWith($"/teams/{Squad}/opponents?sent=true", Navigation.Uri, StringComparison.Ordinal));
        using var body = JsonDocument.Parse(BodyOf($"POST api/squads/{Squad}/offers"));
        Assert.Equal((Ad, 7, 7, 300, "Balanced"), (body.RootElement.GetProperty("adId").GetString(), body.RootElement.GetProperty("venueId").GetInt32(),
            body.RootElement.GetProperty("teamSize").GetInt32(), body.RootElement.GetProperty("pricePerPlayer").GetInt32(), body.RootElement.GetProperty("tempo").GetString()));
        Assert.Equal(DateTimeOffset.Parse("2026-12-10T21:00:00+03:00"), body.RootElement.GetProperty("startsAt").GetDateTimeOffset());
    }

    [Fact]
    public void AReadyMatch_OnlyAsksForThePrice_AndSaysARefusalPlainly()
    {
        Manage();
        Api.On($"GET api/squads/{Squad}/offer-target", HttpStatusCode.OK, Target(ForMatch));
        Api.On($"POST api/squads/{Squad}/offers", () => FakeApi.Problem(HttpStatusCode.Conflict, "squad.match_too_close"));
        var page = Open<OfferPage>($"/offers/new?matchId={RivalMatch}");

        page.WaitForAssertion(() => Assert.Contains("Moda Halısaha", page.Find("[data-ready]").TextContent));
        Assert.Empty(page.FindAll("#venue"));
        Assert.Equal("200", page.Find("#price").GetAttribute("value"));
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Takımın bu saate iki saatten yakın başka bir maçı var.", page.Find(".form-error").TextContent));
        using var body = JsonDocument.Parse(BodyOf($"POST api/squads/{Squad}/offers"));
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("venueId").ValueKind);
    }

    // ---- Takımın rakip işleri ----

    private static string Board(string incoming = "", string code = "null") => $$"""
        {"squad":{{Ours}},"tempo":"Balanced","offerCode":{{code}},"ads":[{"id":"{{Ad}}","day":"2026-12-10","slot":"Any","teamSize":7,"tempo":null,"expiresAt":"2026-12-11T03:00:00+00:00"}],
         "incoming":[{{incoming}}],"outgoing":[],"pastOpponents":[{"squad":{{Theirs}},"lastPlayedAt":"2026-11-30T17:00:00+00:00","us":5,"them":3,"canOffer":true}]}
        """;

    private static string Incoming(bool canCounter = true) => $$"""
        {"id":"{{Offer}}","other":{{Theirs}},"record":{{Record}},"startsAt":"2026-12-06T17:00:00+00:00","venueId":7,"venueName":"Arena Halısaha","districtName":"Kadıköy","teamSize":7,
         "pricePerPlayer":300,"tempo":"Balanced","expiresAt":"2026-12-06T12:00:00+00:00","commonPlayers":1,"canCounter":{{(canCounter ? "true" : "false")}},"sentByMe":false}
        """;

    private IRenderedComponent<SquadOpponentsPage> OpenBoard(string board)
    {
        Api.On($"GET api/squads/{Squad}/opponents", HttpStatusCode.OK, board);
        Navigation.NavigateTo($"/teams/{Squad}/opponents");
        return Render<SquadOpponentsPage>(p => p.Add(x => x.SquadId, Guid.Parse(Squad)));
    }

    [Fact]
    public void AnIncomingOffer_IsAccepted_AndOpensTheMatch()
    {
        Api.On($"POST api/squad-offers/{Offer}/accept", HttpStatusCode.OK, $$"""{"matchId":"{{Match}}"}""");
        var page = OpenBoard(Board(Incoming()));

        var card = page.WaitForElement("[data-incoming]");
        Assert.Contains("Arena Halısaha, Kadıköy. 7'ye 7, kişi başı 300 TL".ToUpperInvariant(), card.TextContent.Replace('’', '\'').ToUpperInvariant());
        Assert.Contains("Cevap için 2 gün var.", card.TextContent);
        Assert.Equal($"/offers/new?team={Squad}&counter={Offer}", page.Find("[data-counter]").GetAttribute("href"));
        page.Find("[data-accept]").Click();

        page.WaitForAssertion(() => Assert.EndsWith($"/matches/{Match}", Navigation.Uri, StringComparison.Ordinal));
    }

    [Fact]
    public void AnOfferForOurOwnMatch_HasNoOtherTime_AndAGoneOneIsExplained()
    {
        Api.On($"POST api/squad-offers/{Offer}/accept", () => FakeApi.Problem(HttpStatusCode.Conflict, "squad_offer.not_open"));
        var page = OpenBoard(Board(Incoming(canCounter: false)));

        page.WaitForElement("[data-accept]").Click();

        Assert.Empty(page.FindAll("[data-counter]"));
        page.WaitForAssertion(() => Assert.Contains("Bu teklif artık geçerli değil", page.Markup));
    }

    [Fact]
    public void AnAd_IsPostedWithoutAVenue_ByDefault()
    {
        Api.On($"POST api/squads/{Squad}/ads", HttpStatusCode.Created, $$"""{"id":"{{Ad}}"}""");
        var page = OpenBoard(Board());

        page.WaitForElement("[data-no-venue]");
        Assert.True(page.Find("[data-no-venue]").HasAttribute("checked"));
        page.Find("form").Submit();
        Assert.Equal("Gün seç.", page.Find("#ad-error").TextContent);

        page.Find("#ad-day").Change("2026-12-12");
        page.Find("[data-slot='Night']").Click();
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Contains("İlan yayında", page.Markup));
        Assert.Equal("""{"day":"2026-12-12","slot":"Night","teamSize":7,"tempo":"Balanced"}""", BodyOf($"POST api/squads/{Squad}/ads"));

        page.Find("[data-has-venue]").Change(true);
        Assert.Equal($"/matches/new?team={Squad}&seek=true", page.Find("[data-open-match]").GetAttribute("href"));
    }

    [Fact]
    public void TheOfferLink_IsShown_AndPastOpponentsCanBeOffered()
    {
        var page = OpenBoard(Board(code: $"\"{Offer}\""));

        page.WaitForAssertion(() => Assert.EndsWith($"/o/{Offer}", page.Find("[data-offer-link]").GetAttribute("value"), StringComparison.Ordinal));
        Assert.Contains("5–3", page.Find("[data-past]").TextContent);
        Assert.Equal($"/offers/new?to={Rival}&team={Squad}", page.Find("[data-past] a").GetAttribute("href"));
    }

    // ---- Bağlı maç ----

    private static string Detail(string state) => $$"""
        {"id":"{{Match}}","type":"WithOpponent","state":"{{state}}","startsAt":"2026-12-04T17:00:00+00:00","capacity":7,"teamSize":7,"missingPlayers":0,"description":null,
         "organizer":{"displayName":"Ahmet Y."},
         "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd. 1","latitude":40.98,"longitude":29.03,"isActive":true,"district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"} },
         "viewer":{"relation":"Participant","requestId":null,"actions":[]},
         "squad":{"id":"{{Squad}}","name":"Kartallar","color":"Blue","isAnnounced":true,"isListed":false,"isMember":true,"canManage":true,"myAnswer":true,"coming":7,"waiting":0,"opponentMatchId":"{{RivalMatch}}","seeksOpponent":false}
        }
        """;

    private static string Pairing(string rest) => $$"""
        {"opponentMatchId":"{{RivalMatch}}","us":{{Ours}},"them":{{Theirs}},"organizerName":"Emre T.","organizerPhone":"0555 111 22 33",{{rest}}
        }
        """;

    private static string RosterOf(string name) => $$"""
        {"players":[{"displayName":"{{name}}","position":"Forward","isOrganizer":true,"isMe":false}],"externalPlayerCount":0,
         "lineup":{"hasOpponent":true,"teams":[{"team":"A","formation":"1","slots":[{"line":"Forward","player":0,"external":false},{"line":"Goalkeeper","player":null,"external":false}]}]}
        }
        """;

    private IRenderedComponent<MatchPage> OpenMatch(string pairing, string state = "Open")
    {
        Api.On($"GET api/matches/{Match}", HttpStatusCode.OK, Detail(state));
        Api.On($"GET api/matches/{Match}/roster", HttpStatusCode.OK, RosterOf("Ahmet Y."));
        Api.On($"GET api/matches/{RivalMatch}/roster", HttpStatusCode.OK, RosterOf("Emre T."));
        Api.On($"GET api/matches/{Match}/opponent", HttpStatusCode.OK, Pairing(pairing));
        Navigation.NavigateTo($"/matches/{Match}");
        return Render<MatchPage>(p => p.Add(m => m.MatchId, Guid.Parse(Match)));
    }

    private const string Fresh = "\"weBook\":true,\"venueIsBooked\":false,\"canManage\":true,\"change\":null,\"score\":null,\"canWriteScore\":false,\"isOver\":false";

    [Fact]
    public void ThePairedMatch_ShowsBothTeamsOnThePitch_AndAsksForTheVenue()
    {
        Api.On($"POST api/matches/{Match}/venue-booked", NoContent);
        var page = OpenMatch(Fresh);

        page.WaitForAssertion(() => Assert.Contains("Rakip: Bucak United", page.Find("[data-opponent]").TextContent));
        Assert.Equal(["Bucak United · 1", "Kartallar · 1"], page.FindAll(".pitch-team").Select(t => t.TextContent.Trim()));
        Assert.Equal(["Ahmet Y.", "Emre T."], page.FindAll(".player-name").Select(t => t.TextContent).Where(n => !n.StartsWith("boş", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Equal("tel:05551112233", page.Find("[data-call-organizer]").GetAttribute("href"));
        Assert.Contains("Sahayı sizin takım tutacak.", page.Find("[data-venue-status]").TextContent);
        page.Find("[data-venue-booked]").Click();
        page.WaitForAssertion(() => Assert.Contains($"POST api/matches/{Match}/venue-booked", Api.Routes));
    }

    [Fact]
    public void AProposedChange_IsAnswered_ByTheManagersOnly()
    {
        const string Change = "\"change\":{\"byUs\":false,\"venueId\":8,\"venueName\":\"Demo Arena\",\"startsAt\":\"2026-12-05T18:00:00+00:00\"}";
        Api.On($"POST api/matches/{Match}/change/accept", NoContent);
        var page = OpenMatch(Fresh.Replace("\"change\":null", Change, StringComparison.Ordinal));

        page.WaitForAssertion(() => Assert.Contains("Bucak United değişiklik öneriyor", page.Find("[data-change]").TextContent));
        Assert.Contains("Yarın 21:00, Demo Arena", page.Find("[data-change]").TextContent);
        page.Find("[data-accept-change]").Click();
        page.WaitForAssertion(() => Assert.Contains($"POST api/matches/{Match}/change/accept", Api.Routes));

        var member = OpenMatch(Fresh.Replace("\"change\":null", Change, StringComparison.Ordinal).Replace("\"canManage\":true", "\"canManage\":false", StringComparison.Ordinal));
        member.WaitForAssertion(() => Assert.NotNull(member.Find("[data-change]")));
        Assert.Empty(member.FindAll("[data-accept-change], [data-venue-booked], [data-propose]"));
    }

    [Fact]
    public void TheirScore_IsApproved_OrWrittenAgain()
    {
        const string Score = "\"weBook\":true,\"venueIsBooked\":true,\"canManage\":true,\"change\":null,\"score\":{\"us\":3,\"them\":5,\"byUs\":false,\"isAgreed\":false,\"acceptedAt\":\"2026-12-05T17:00:00+00:00\"},\"canWriteScore\":true,\"isOver\":false";
        Api.On($"PUT api/matches/{Match}/score", NoContent);
        Api.On($"POST api/matches/{Match}/score/approve", NoContent);
        var page = OpenMatch(Score, "Completed");

        page.WaitForAssertion(() => Assert.Contains("Skor doğru mu?", page.Find("[data-score]").TextContent));
        Assert.Contains("Bucak United yazdı. 29 saat içinde cevap verilmezse kabul edilir.", page.Find("[data-score]").TextContent);
        page.Find("[data-wrong-score]").Click();
        page.Find("[data-send-score]").Click();
        page.WaitForAssertion(() => Assert.Equal("""{"scoreA":3,"scoreB":5}""", BodyOf($"PUT api/matches/{Match}/score")));
        page.WaitForElement("[data-approve-score]").Click();
        page.WaitForAssertion(() => Assert.Contains($"POST api/matches/{Match}/score/approve", Api.Routes));
    }

    [Fact]
    public void Home_ListsOffersAndScores()
    {
        Api.On("GET api/me/home", HttpStatusCode.OK, $$"""
            {"next":null,"upcomingMatches":0,"questions":[],"rostersToChoose":[],"statsToApprove":[],"squadInvitations":[],"matchInvitations":[],
             "offers":[{"squad":{{Ours}},"count":2}],"scoresToApprove":[{"matchId":"{{Match}}","opponentName":"Bucak United","us":3,"them":5,"startsAt":"2026-12-03T17:00:00+00:00"}]}
            """);
        var page = Open<HomeFeedPage>("/home");

        page.WaitForAssertion(() => Assert.Contains("2 maç teklifi geldi", page.Find("[data-offers]").TextContent));
        Assert.Contains("Skor doğru mu? 3–5", page.Find("[data-score]").TextContent);
        Assert.Empty(page.FindAll("[data-nothing-waits]"));
    }

    // ---- Metinler ----

    [Theory]
    [InlineData(4, AvailabilitySlot.Evening, "Bugün akşam")]
    [InlineData(5, AvailabilitySlot.Night, "Yarın gece")]
    [InlineData(10, AvailabilitySlot.Any, "Perşembe")]
    [InlineData(11, AvailabilitySlot.Day, "11 Ara gündüz")]
    public void AnAdsDay_ReadsLikeSpeech(int day, AvailabilitySlot slot, string expected) =>
        Assert.Equal(expected, OpponentText.When(new DateOnly(2026, 12, day), slot, new DateOnly(2026, 12, 4)));

    [Fact]
    public void EveryNewNotification_HasItsOwnSentence_AndAPlaceToGo()
    {
        foreach (var type in Enum.GetValues<NotificationType>().Where(t => (int)t is >= 40 and <= 50))
        {
            var squadOnly = (int)type <= 42;
            var notification = new Notification(
                Guid.NewGuid(), type, squadOnly ? null : Guid.Parse(Match), "Kaan K.", null, null, DateTimeOffset.UnixEpoch, false, null, Guid.Parse(Squad), "Kartallar");
            Assert.NotEqual("Maçında bir gelişme var", NotificationText.Sentence(notification));
            Assert.Equal(type == NotificationType.SquadOfferRejected, NotificationText.Tone(type) == "bad");
            Assert.Equal(squadOnly ? $"/teams/{Squad}/opponents" : $"/matches/{Match}", NotificationText.Href(notification));
        }
    }
}
