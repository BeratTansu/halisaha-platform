using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.JSInterop;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Maç detayı (Dilim 13): sunucunun verdiği düğmeler, her işten sonra yeniden okuma, ayrılmada onay, davet cevabı,
/// kadroda "sen", paylaş, bulunamadı ve hata.
/// </summary>
public sealed class MatchPageTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");
    private static readonly Guid RequestId = Guid.Parse("8d2e3f40-5b6c-4d7e-9f80-1b2c3d4e5f60");
    private static readonly string Detail = $"GET api/matches/{MatchId}";
    private static readonly string Roster = $"GET api/matches/{MatchId}/roster";

    public MatchPageTests()
    {
        SignIn();
        Api.On(Roster, HttpStatusCode.OK, RosterJson(meIsMert: false));
    }

    [Fact]
    public void ShowsTheMatch_WithTheRoster_AndTheDescriptionAsPlainText()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply", description: "<b>Kramponsuz</b> gelmeyin."));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Bugün 20:00", page.Find(".match-title").TextContent));
        Assert.Equal("Karma maç · 7'ye 7 · 2 kişi dışarıdan", page.Find(".match-title + p").TextContent);
        Assert.Equal("Arena Halısaha", page.Find(".card .name").TextContent);
        // Dilim 17: +1'ler de satır satır; adı yoksa "+1", pozisyonu yoksa öyle yazar.
        Assert.Equal(["Ahmet Y. · Organizatör", "Mert K.", "+1 · dışarıdan", "+1 · dışarıdan"],
            page.FindAll(".roster li > span:first-child").Select(s => s.TextContent));
        Assert.All(page.FindAll(".roster li.guest .muted"), s => Assert.Equal("Pozisyonu belli değil", s.TextContent));
        var description = page.Find(".description");
        Assert.Equal("<b>Kramponsuz</b> gelmeyin.", description.TextContent); // etiket metin olarak, çalışmaz
        Assert.Empty(description.QuerySelectorAll("b"));
    }

    [Fact]
    public void SignedOut_ShowsThePublicPage_AndAsksNothingElse() // Dilim 37
    {
        Tokens.Clear();
        Api.On($"GET api/public/matches/{MatchId}", HttpStatusCode.OK, """
            {"type":"Mixed","state":"Open","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,"teamSize":7,"missingPlayers":3,"pricePerPlayer":200,
             "venue":{"name":"Arena Halısaha","address":"Moda Cd. No: 1","district":"Kadıköy","province":"İstanbul","latitude":40.98,"longitude":29.03,
                      "features":{"cover":"Covered","teamSizes":[],"hasShower":null,"hasParking":null}}}
            """);

        var page = OpenMatch();

        page.WaitForElement("[data-public-match]");
        Assert.Equal("Bugün 20:00", page.Find(".match-title").TextContent);
        Assert.Equal($"/register?returnUrl=%2Fmatches%2F{MatchId}", page.Find("[data-join]").GetAttribute("href"));
        Assert.Equal($"/login?returnUrl=%2Fmatches%2F{MatchId}", page.Find("[data-sign-in]").GetAttribute("href"));
        Assert.Equal([$"GET api/public/matches/{MatchId}"], Api.Routes);
        Assert.Equal("/search", page.Find("a.back").GetAttribute("href")); // paylaşılan bağlantı: geçmişte dönecek sayfa yok
    }

    [Fact]
    public void Applying_WithoutAPosition_AsksIt_ThenAppliesByItself() // Dilim 37
    {
        var apply = $"POST api/matches/{MatchId}/applications";
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));
        Api.On(apply, () => Api.Routes.Contains("PUT api/me/position")
            ? new HttpResponseMessage(HttpStatusCode.Created)
            : FakeApi.Problem(HttpStatusCode.Conflict, "profile.position_required"));
        Api.On("PUT api/me/position", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenMatch();

        page.WaitForElement("button[data-action='Apply']").Click();
        page.WaitForElement("[data-position='Goalkeeper']").Click();

        page.WaitForAssertion(() => Assert.Equal(2, Api.Routes.Count(r => r == apply)));
        Assert.Equal("""{"position":"Goalkeeper"}""", Api.Requests.Single(r => r.Route == "PUT api/me/position").Body);
        Assert.Empty(page.FindAll("[data-position]"));
    }

    [Fact]
    public void Venue_LeadsToDirections_AndIsCalledOnlyWhenItHasANumber() // Dilim 36
    {
        var json = DetailJson("None", null, "Apply");
        Api.On(Detail, HttpStatusCode.OK, json);
        var page = OpenMatch();
        page.WaitForElement("[data-directions]");
        Assert.Equal("https://www.google.com/maps/dir/?api=1&destination=40.98%2C29.03", page.Find("[data-directions]").GetAttribute("href"));
        Assert.Contains("noreferrer", page.Find("[data-directions]").GetAttribute("rel"), StringComparison.Ordinal);
        Assert.Empty(page.FindAll("[data-call-venue], [data-features]"));

        Api.On(Detail, HttpStatusCode.OK, json.Replace("\"isActive\":true,",
            """ "isActive":true,"phone":"02165551234","features":{"cover":"Covered","teamSizes":[7],"hasShower":true,"hasParking":null},""", StringComparison.Ordinal));
        page = OpenMatch();
        Assert.Equal("tel:02165551234", page.WaitForElement("[data-call-venue]").GetAttribute("href"));
        Assert.Equal(["Kapalı saha", "7'ye 7", "Duş var"], page.FindAll(".venue-chip").Select(c => c.TextContent));
    }

    [Fact]
    public void Guests_AreListedByName_WithTheirPosition() // Dilim 17
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));
        Api.On(Roster, HttpStatusCode.OK, """
            {"players":[{"displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"isMe":false,"phone":null}],"externalPlayerCount":1,
             "guests":[{"id":"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","displayName":"Eren E.","position":"Goalkeeper"}]}
            """);

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Eren E. · dışarıdan", page.Find(".roster li.guest > span:first-child").TextContent));
        Assert.Equal("Kaleci", page.Find(".roster li.guest .muted").TextContent);
    }

    [Theory]
    [InlineData("Organizer", "Manage", "Open")]
    [InlineData("Participant", "Rate", "Completed")]
    public void ManageAndRate_FromTheServer_DoNotBreakThePage_AndAreNotDrawnAsCommands(string relation, string action, string state)
    {
        // Dilim 14 commit 2: API yeni eylemleri gönderir; istemci enum'u onları tanır (tanımasa sayfa açılmazdı) ama
        // komut düğmesi çizmez: ikisi de başka bir sayfaya giriş.
        Api.On(Detail, HttpStatusCode.OK, DetailJson(relation, null, action, state: state));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Bugün 20:00", page.Find(".match-title").TextContent));
        Assert.Empty(page.FindAll("button[data-action]"));
    }

    [Fact]
    public void TheOrganizer_GetsALinkToTheManageScreen_OthersDoNot()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", null, "Manage"));
        var page = OpenMatch();
        page.WaitForAssertion(() => Assert.Equal($"/matches/{MatchId}/manage", page.Find("[data-manage]").GetAttribute("href")));

        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));
        var other = OpenMatch();
        other.WaitForElement("button[data-action='Leave']");
        Assert.Empty(other.FindAll("[data-manage]"));
    }

    [Fact]
    public void APresentPlayer_GetsALinkToRate()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Rate", state: "Completed"));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal($"/matches/{MatchId}/rate", page.Find("[data-rate]").GetAttribute("href")));
        Assert.Empty(page.FindAll("[data-rate-hint]"));
    }

    [Theory]
    [InlineData("Participant", true)] // yoklama girilmedi ya da gelmedi ya da süre doldu: cümle üçünü de doğru anlatır
    [InlineData("Organizer", false)]
    [InlineData("None", false)]
    public void WithoutRate_OnlyAPlayerOnTheRoster_IsToldWhy(string relation, bool hint)
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson(relation, null, "", state: "Completed"));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Bugün 20:00", page.Find(".match-title").TextContent));
        Assert.Equal(hint, page.FindAll("[data-rate-hint]").Count == 1);
        Assert.Empty(page.FindAll("[data-rate]"));
    }

    [Fact]
    public void ANumberTheServerGives_BecomesACallButton_MyOwnIsOnlyNoted()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));
        Api.On(Roster, HttpStatusCode.OK,
            "{\"players\":[{\"displayName\":\"Ahmet Y.\",\"position\":\"Midfielder\",\"isOrganizer\":true,\"isMe\":false,\"phone\":\"+90 532 418 27 17\"},"
            + "{\"displayName\":\"Mert K.\",\"position\":\"Goalkeeper\",\"isOrganizer\":false,\"isMe\":true,\"phone\":\"0541 200 30 40\"},"
            + "{\"displayName\":\"Emre D.\",\"position\":\"Defender\",\"isOrganizer\":false,\"isMe\":false,\"phone\":null}],\"externalPlayerCount\":0}");

        var page = OpenMatch();

        page.WaitForElement(".call");
        var call = Assert.Single(page.FindAll(".call")); // Emre göstermiyor; kendi numaram düğme değil
        Assert.Equal(("tel:+905324182717", "Ara: Ahmet Y."), (call.GetAttribute("href"), call.GetAttribute("aria-label")));
        Assert.Equal("numaran görünüyor", page.Find("[data-my-phone]").TextContent);
        Assert.Equal("Numaralar maç başlangıcından 3 saat sonra gizlenir.", page.Find("[data-phone-hint]").TextContent);
    }

    [Fact]
    public void WithoutNumbers_NoCallButtonAndNoHint()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));

        var page = OpenMatch();

        page.WaitForElement(".roster");
        Assert.Empty(page.FindAll(".call"));
        Assert.Empty(page.FindAll("[data-phone-hint]"));
    }

    [Fact]
    public void MyRow_IsMarked()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));
        Api.On(Roster, HttpStatusCode.OK, RosterJson(meIsMert: true));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Mert K. (sen)", page.Find(".roster li.me > span").TextContent));
    }

    [Theory]
    [InlineData("None", null, "Apply", null, "Başvur", "Başvurun organizatörün listesine düşer.")]
    [InlineData("Applicant", "req", "Withdraw", "Başvurun organizatörde bekliyor.", "Başvuruyu geri çek", null)]
    [InlineData("Participant", null, "Leave", "Kadrodasın.", "Maçtan ayrıl", null)]
    [InlineData("Invited", "req", "AcceptInvitation,DeclineInvitation", "Ahmet Y. seni bu maça çağırdı.", "Daveti kabul et|Daveti reddet", null)]
    [InlineData("Organizer", null, "", "Senin maçın.", "", null)]
    [InlineData("Rejected", null, "", "Bu maça başvurun kabul edilmedi.", "", null)]
    [InlineData("Removed", null, "", "Organizatör seni bu maçın kadrosundan çıkardı.", "", null)] // Dilim 16
    public void TheButtons_AreExactlyTheOnesTheServerGave(
        string relation, string? request, string actions, string? text, string buttons, string? hint)
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson(relation, request is null ? null : RequestId, actions));

        var page = OpenMatch();

        page.WaitForElement(".viewer");
        Assert.Equal(text, page.FindAll(".viewer-text").SingleOrDefault()?.TextContent);
        Assert.Equal(buttons, string.Join("|", page.FindAll(".viewer button[data-action]").Select(b => b.TextContent.Trim())));
        Assert.Equal(hint, page.FindAll(".viewer .hint").SingleOrDefault()?.TextContent);
    }

    [Fact]
    public void AFullMatch_StillTakesApplications_AndSaysTheyWait()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply", state: "Full", missing: 0));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Maç dolu. Başvurun bekler; yer açılırsa organizatör kabul eder.", page.Find(".viewer .hint").TextContent));
        Assert.Equal(["Dolu"], page.FindAll(".badges .badge").Select(b => b.TextContent)); // Dilim 15: durum söylüyor, ikinci "Dolu" yok
    }

    [Fact]
    public void InvitedToAFullMatch_OnlyDeclineIsOffered_AndItSaysWhy()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Invited", RequestId, "DeclineInvitation", state: "Full", missing: 0));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Maç doldu. Yer açılırsa daveti kabul edebilirsin.", page.Find(".viewer .hint").TextContent));
    }

    [Theory]
    [InlineData("Apply", null, "POST api/matches/{0}/applications", "Başvurun gönderildi.")]
    [InlineData("Withdraw", "req", "POST api/matches/{0}/requests/{1}/withdraw", "Başvurun geri çekildi.")]
    [InlineData("AcceptInvitation", "req", "POST api/matches/{0}/requests/{1}/accept", "Kadroya katıldın.")]
    [InlineData("DeclineInvitation", "req", "POST api/matches/{0}/requests/{1}/reject", "Daveti reddettin.")]
    public void PressingAButton_CallsItsEndpoint_ThenReadsTheMatchAgain(string action, string? request, string route, string done)
    {
        var endpoint = string.Format(System.Globalization.CultureInfo.InvariantCulture, route, MatchId, RequestId);
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Invited", request is null ? null : RequestId, action));
        Api.On(endpoint, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenMatch();
        page.WaitForElement("button[data-action]");

        page.Find("button[data-action]").Click();

        page.WaitForAssertion(() => Assert.Equal(done, page.Find(".viewer .notice").TextContent));
        Assert.Contains(endpoint, Api.Routes);
        Assert.Equal(2, Api.Routes.Count(r => r == Detail)); // durumu sunucu söyler: yeniden okundu
    }

    [Theory]
    [InlineData("?from=suggestion", "?source=Suggestion")]
    [InlineData("?from=search", "?source=Search")]
    [InlineData("", "")]                       // paylaşılan bağlantı: kaynak bilinmiyor
    [InlineData("?from=whatsapp", "")]         // tanımadığımız değer sunucuya gitmez
    public void Applying_TellsWhereThePlayerCameFrom(string from, string source) // Dilim 20, karar 20-7
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));
        Api.On($"POST api/matches/{MatchId}/applications", () => new HttpResponseMessage(HttpStatusCode.Created));
        var page = OpenMatch(from);
        page.WaitForElement("button[data-action]");

        page.Find("button[data-action]").Click();

        page.WaitForAssertion(() => Assert.Contains($"/api/matches/{MatchId}/applications{source}", Api.Urls));
    }

    [Fact]
    public void Leaving_AsksFirst_AndNothingHappensOnVazgec()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));
        Api.On($"POST api/matches/{MatchId}/leave", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenMatch();
        page.WaitForElement("button[data-action]");

        page.Find("button[data-action]").Click();
        Assert.Equal("Maçtan ayrılmak istiyor musun?", page.Find("[role=dialog] h2").TextContent);
        page.Find("[role=dialog] .secondary").Click();

        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.DoesNotContain($"POST api/matches/{MatchId}/leave", Api.Routes);

        page.Find("button[data-action]").Click();
        page.Find("[role=dialog] .danger").Click();

        page.WaitForAssertion(() => Assert.Equal("Maçtan ayrıldın.", page.Find(".viewer .notice").TextContent));
        Assert.Contains($"POST api/matches/{MatchId}/leave", Api.Routes);
    }

    [Fact]
    public void ARejection_ShowsTheTurkishText_AndTheButtonsAreReadAgain()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Invited", RequestId, "AcceptInvitation,DeclineInvitation"));
        Api.On($"POST api/matches/{MatchId}/requests/{RequestId}/accept", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.full"));
        var page = OpenMatch();
        page.WaitForElement("button[data-action]");

        // Bu arada maç doldu: sunucu yeniden okunduğunda yalnızca "reddet" verir.
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Invited", RequestId, "DeclineInvitation", state: "Full", missing: 0));
        page.Find("button[data-action='AcceptInvitation']").Click();

        page.WaitForAssertion(() => Assert.Equal("Maç doldu.", page.Find(".viewer .error-box p").TextContent));
        Assert.Equal(["Daveti reddet"], page.FindAll("button[data-action]").Select(b => b.TextContent.Trim()));
    }

    [Fact]
    public void WhileAnActionIsOnTheWay_TheButtonsAreDisabled() // çift dokunuş iki istek göndermesin
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));
        Api.OnAsync($"POST api/matches/{MatchId}/applications", () => answer.Task);
        var page = OpenMatch();
        page.WaitForElement("button[data-action]");

        page.Find("button[data-action]").Click();

        page.WaitForAssertion(() => Assert.True(page.Find("button[data-action]").HasAttribute("disabled")));
        answer.SetResult(new HttpResponseMessage(HttpStatusCode.Created));
        page.WaitForAssertion(() => Assert.False(page.Find("button[data-action]").HasAttribute("disabled")));
        Assert.Single(Api.Routes, r => r == $"POST api/matches/{MatchId}/applications");
    }

    [Fact]
    public void UnknownMatch_SaysSo_AndOffersTheSearch()
    {
        Api.On(Detail, () => FakeApi.Problem(HttpStatusCode.NotFound, "match.not_found"));
        Api.On(Roster, () => FakeApi.Problem(HttpStatusCode.NotFound, "match.not_found"));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Bu maç bulunamadı.", page.Find(".empty-title").TextContent));
        Assert.Equal("/search", page.Find(".empty-state a").GetAttribute("href"));
    }

    [Fact]
    public void AServerError_ShowsTheBox_AndRetryReadsAgain()
    {
        Api.On(Detail, () => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var page = OpenMatch();
        page.WaitForElement(".error-box");

        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));
        page.Find(".error-box button").Click();

        page.WaitForAssertion(() => Assert.Equal("Bugün 20:00", page.Find(".match-title").TextContent));
    }

    [Theory]
    [InlineData("copied", "Link kopyalandı.")]
    [InlineData("failed", "Paylaşılamadı. Adres çubuğundaki linki kopyalayabilirsin.")]
    [InlineData("shared", null)] // paylaşım menüsü kendisi söyledi
    [InlineData("cancelled", null)]
    public void Share_SendsTheSitesAddress_NotTheAppsOwn(string outcome, string? text)
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "Apply"));
        var share = JSInterop.Setup<string>("halisahaShare.share", _ => true);
        share.SetResult(outcome);
        var page = OpenMatch();
        page.WaitForElement(".match-title");

        page.FindAll("button").Single(b => b.TextContent == "Paylaş").Click();

        Assert.Equal($"https://halisaha.test/matches/{MatchId}", share.Invocations.Single().Arguments[0]);
        Assert.Equal(text, page.FindAll("#share-status").SingleOrDefault()?.TextContent);
    }

    [Theory]
    [InlineData("Open", 9, "9 kişi lazım|5 kişi hazır", true)]
    [InlineData("Full", 0, "Kadro tamam|14 kişi hazır", false)]
    [InlineData("Cancelled", 9, null, false)]
    public void TheBox_SaysHowManyAreNeeded_AndIsYellowOnlyWhileSomeoneIs(string state, int missing, string? count, bool yellow)
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("None", null, "", state: state, missing: missing));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("20:00", page.Find(".match-title .clock").TextContent));
        Assert.Equal(count, page.FindAll("[data-count] > *") is { Count: 2 } b ? $"{b[0].TextContent}|{b[1].TextContent}" : null);
        Assert.Equal(yellow, page.Find(".viewer").ClassList.Contains("needed"));
    }

    // ---- Kadro sahada (Dilim 15, Formasyon A) ----

    [Fact]
    public void WithALineup_ThePitchIsShownFirst_TheListStaysOnThePage_Hidden()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson);

        var page = OpenMatch();

        page.WaitForElement("svg.pitch");
        Assert.Equal("true", page.Find("[data-view=pitch]").GetAttribute("aria-pressed"));
        Assert.True(page.Find("ul.roster").HasAttribute("hidden"));
        Assert.Equal("Kadro sahada: 4 yer, 3 dolu, 1 boş. Takım 1 dizilişi 1-0-0, Takım 2 dizilişi 1-0-0.",
            page.Find("svg.pitch").GetAttribute("aria-label"));
        Assert.Equal("MK", page.Find(".token.me text").TextContent); // beyaz kutudaki sensin
        Assert.Single(page.FindAll(".token.external"));
        Assert.Single(page.FindAll(".token.empty"));
    }

    [Fact]
    public void Liste_ShowsTheListAndHidesThePitch_Saha_BringsItBack()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson);
        var page = OpenMatch();
        page.WaitForElement("svg.pitch");

        page.Find("[data-view=list]").Click();

        Assert.Empty(page.FindAll("svg.pitch"));
        Assert.False(page.Find("ul.roster").HasAttribute("hidden"));
        Assert.Equal("true", page.Find("[data-view=list]").GetAttribute("aria-pressed"));

        page.Find("[data-view=pitch]").Click();
        Assert.Single(page.FindAll("svg.pitch"));
    }

    [Fact]
    public void WithoutALineup_OnlyTheListIsShown()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "Leave"));

        var page = OpenMatch();

        page.WaitForElement("ul.roster");
        Assert.False(page.Find("ul.roster").HasAttribute("hidden"));
        Assert.Empty(page.FindAll(".roster-view"));
    }

    // 4 kişilik karma: A'da kaleci Ahmet ve dışarıdan biri, B'de kaleci Mert (sen) ve bir boş yer.
    private const string LineupRosterJson = """
        {"players":[{"displayName":"Ahmet Y.","position":"Goalkeeper","isOrganizer":true,"isMe":false},
                    {"displayName":"Mert K.","position":"Goalkeeper","isOrganizer":false,"isMe":true}],
         "externalPlayerCount":1,
         "lineup":{"hasOpponent":false,"teams":[
            {"team":"A","formation":"1-0-0","slots":[{"line":"Goalkeeper","player":0,"external":false},{"line":"Defender","player":null,"external":true}]},
            {"team":"B","formation":"1-0-0","slots":[{"line":"Goalkeeper","player":1,"external":false},{"line":"Defender","player":null,"external":false}]}]}}
        """;

    // ---- Maçın oyuncusu ve kadroda sayı (Dilim 22, N22-8) ----

    // Dilim 22: tamamlanmış maçın sahası oynanan kadro; "takımlar maç günü kurulur" artık yanlış olurdu.
    [Fact]
    public void APlayedLineup_SaysThisIsHowTheMatchWasPlayed()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "", state: "Completed", missing: 0));
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson.Replace("\"externalPlayerCount\":1,", "\"externalPlayerCount\":1,\"playedLineup\":\"Plan\",", StringComparison.Ordinal));
        var page = OpenMatch();
        page.WaitForAssertion(() => Assert.Equal("Maçta böyle oynandı. Beyaz kutudaki sensin.", page.Find("[data-pitch-note]").TextContent));

        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson);
        var open = OpenMatch();
        open.WaitForAssertion(() => Assert.StartsWith("Takımlar maç günü kurulur", open.Find("[data-pitch-note]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void AnAnnouncedMvp_IsShownByName_ATieIsShared_AndAPlusOneUsesTheOrganizersName()
    {
        var detail = DetailJson("Participant", null, "", state: "Completed", missing: 0);
        Api.On(Detail, HttpStatusCode.OK, detail[..detail.LastIndexOf('}')]
            + ""","mvp":{"winners":[{"displayName":"Mert K.","isGuest":false},{"displayName":null,"isGuest":true}]}}""");
        Api.On(Roster, HttpStatusCode.OK, RosterJson(meIsMert: true));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Mert K. · Ahmet Y.'nin +1'i (ortak)", page.Find("[data-mvp] .mvp-names").TextContent));
    }

    [Fact]
    public void TooFewVotes_SaysSo_AndBeforeTheResultThereIsNoMvpCard()
    {
        var detail = DetailJson("Participant", null, "", state: "Completed", missing: 0);
        Api.On(Detail, HttpStatusCode.OK, detail[..detail.LastIndexOf('}')] + ""","mvp":{"winners":[]}}""");
        Api.On(Roster, HttpStatusCode.OK, RosterJson(meIsMert: true));
        var page = OpenMatch();
        page.WaitForAssertion(() => Assert.Equal("Yeterli oy çıkmadı.", page.Find("[data-mvp] .muted").TextContent));

        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "", state: "Completed", missing: 0));
        var before = OpenMatch();
        before.WaitForElement(".roster");
        Assert.Empty(before.FindAll("[data-mvp]"));
    }

    [Fact]
    public void ThePlayersMatchRecord_IsOnTheRoster_OnlyWhenTheServerSendsIt()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", null, "", state: "Completed", missing: 0));
        Api.On(Roster, HttpStatusCode.OK, RosterJson(meIsMert: true).Replace(
            "\"isOrganizer\":false,", "\"isOrganizer\":false,\"record\":{\"matches\":12,\"mvps\":3},", StringComparison.Ordinal));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal(["12 maç · 3 kez MVP"], page.FindAll("[data-record]").Select(r => r.TextContent)));
    }


    /// <summary>Adrese gidip sayfayı çizer; route parametresini bUnit kendisi doldurmaz, Router'ın verdiği gibi verilir.</summary>
    [Theory] // Dilim 34
    [InlineData(350, "Kişi başı 350 TL · sahada ödenir")]
    [InlineData(null, null)]
    public void ThePrice_IsShownOnlyWhenItWasWritten(int? lira, string? text)
    {
        var json = DetailJson("None", null, "");
        Api.On($"GET api/matches/{MatchId}", HttpStatusCode.OK, lira is null ? json : json.TrimEnd()[..^1] + $",\"pricePerPlayer\":{lira}}}");

        var page = OpenMatch();

        page.WaitForElement(".description");
        Assert.Equal(text, page.FindAll("[data-price]").SingleOrDefault()?.TextContent);
    }

    private IRenderedComponent<MatchPage> OpenMatch(string query = "")
    {
        Navigation.NavigateTo($"/matches/{MatchId}{query}");
        return Render<MatchPage>(p => p.Add(m => m.MatchId, MatchId));
    }

    // ---- Haftalık maç (Dilim 35) ----

    private static string WithWeekly(string detail, string weekly) =>
        detail.TrimEnd()[..^1] + $",\"weekly\":{weekly}}}";

    [Fact]
    public void TheWeeklyQuestion_IsAnsweredWithVarimOrYokum_AndTheHeldSpotsAreExplained()
    {
        var request = Guid.NewGuid();
        Api.On($"GET api/matches/{MatchId}", HttpStatusCode.OK, WithWeekly(
            DetailJson("Invited", request, "AcceptInvitation,DeclineInvitation"), """{"repeats":true,"nextOpened":false,"heldSpots":7,"askedMe":true}"""));
        Api.On($"POST api/matches/{MatchId}/requests/{request}/reject", () => new HttpResponseMessage(HttpStatusCode.NoContent));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal("Ahmet Y. soruyor: bu hafta var mısın?", page.Find(".viewer-text").TextContent));
        Assert.Equal(["Varım", "Bu hafta yokum"], page.FindAll("[data-action]").Select(b => b.TextContent.Trim()));
        Assert.Equal("Her hafta", page.Find("[data-weekly]").TextContent);
        Assert.Equal("7 yer geçen haftanın kadrosu için tutuluyor.", page.Find("[data-held]").TextContent);

        page.Find("[data-action=DeclineInvitation]").Click();

        page.WaitForAssertion(() => Assert.Equal("Tamam, bu hafta yoksun. Fikrin değişirse başvurabilirsin.", page.Find(".viewer .notice").TextContent));
    }

    [Fact]
    public void AnOrdinaryMatch_SaysNothingAboutWeeks()
    {
        Api.On($"GET api/matches/{MatchId}", HttpStatusCode.OK, WithWeekly(
            DetailJson("Invited", Guid.NewGuid(), "AcceptInvitation,DeclineInvitation"), """{"repeats":false,"nextOpened":false,"heldSpots":0,"askedMe":false}"""));

        var page = OpenMatch();

        page.WaitForAssertion(() => Assert.Equal(["Daveti kabul et", "Daveti reddet"], page.FindAll("[data-action]").Select(b => b.TextContent.Trim())));
        Assert.Empty(page.FindAll("[data-weekly], [data-held]"));
    }

    private static string DetailJson(
        string relation, Guid? requestId, string actions, string state = "Open", int missing = 9, string? description = "Kramponsuz gelmeyin.")
    {
        var list = string.Join(",", actions.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(a => $"\"{a}\""));
        var request = requestId is null ? "null" : $"\"{requestId}\"";
        var text = description is null ? "null" : System.Text.Json.JsonSerializer.Serialize(description);
        return $$$"""
            {"id":"{{{MatchId}}}","type":"Mixed","state":"{{{state}}}","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,"teamSize":7,
             "missingPlayers":{{{missing}}},"description":{{{text}}},"organizer":{"displayName":"Ahmet Y."},
             "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1","latitude":40.98,"longitude":29.03,"isActive":true,
                      "district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"}},
             "viewer":{"relation":"{{{relation}}}","requestId":{{{request}}},"actions":[{{{list}}}]}}
            """;
    }

    private static string RosterJson(bool meIsMert) =>
        "{\"players\":[{\"displayName\":\"Ahmet Y.\",\"position\":\"Midfielder\",\"isOrganizer\":true,\"isMe\":false},"
        + "{\"displayName\":\"Mert K.\",\"position\":\"Goalkeeper\",\"isOrganizer\":false,\"isMe\":" + (meIsMert ? "true" : "false") + "}],"
        + "\"externalPlayerCount\":2}";
}
