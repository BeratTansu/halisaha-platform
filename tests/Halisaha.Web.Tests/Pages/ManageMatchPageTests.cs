using System.Net;
using Bunit;
using Halisaha.Web.Components.Manage;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Yönet ekranı (Dilim 14, karar 1A): başvurular, davet (kod ve birlikte oynadıklarım), gönderilen davetler. Kural sunucuda;
/// sayfa çizer, her işten sonra yeniden okur, geç gelen eski cevabı atar.
/// </summary>
public sealed class ManageMatchPageTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");
    private static readonly Guid EmreRequest = Guid.Parse("11111111-aaaa-4aaa-8aaa-111111111111");
    private static readonly Guid CanRequest = Guid.Parse("22222222-aaaa-4aaa-8aaa-222222222222");
    private static readonly Guid BurakInvitation = Guid.Parse("33333333-aaaa-4aaa-8aaa-333333333333");
    private static readonly Guid MertId = Guid.Parse("44444444-aaaa-4aaa-8aaa-444444444444");
    private static readonly string Detail = $"GET api/matches/{MatchId}";
    private static readonly string Requests = $"GET api/matches/{MatchId}/requests";
    private static readonly string Teammates = $"GET api/matches/{MatchId}/invite-suggestions";
    private static readonly string Roster = $"GET api/matches/{MatchId}/roster";
    private static readonly string Attendance = $"GET api/matches/{MatchId}/attendance";

    public ManageMatchPageTests()
    {
        SignIn();
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Open", missing: 2));
        Api.On(Requests, HttpStatusCode.OK, RequestsJson);
        Api.On(Roster, HttpStatusCode.OK,
            """{"players":[{"displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"isMe":true,"phone":null}],"externalPlayerCount":2}""");
        Api.On(Teammates, HttpStatusCode.OK, $$"""[{"playerId":"{{MertId}}","displayName":"Mert K.","position":"Goalkeeper","matchesTogether":3,"lastPlayedAt":"2026-11-28T17:00:00+00:00","reasons":["GoalkeeperNeeded"]}]""");
    }

    private static string RequestsJson => $$$"""
        [{"id":"{{{EmreRequest}}}","type":"Application","player":{"displayName":"Emre D.","position":"Defender","skillLevel":4,
          "rating":{"average":4.2,"count":5},"reliability":{"present":9,"total":10}},"appliedAt":"2026-12-04T10:00:00+00:00"},
         {"id":"{{{CanRequest}}}","type":"Application","player":{"displayName":"Can T.","position":"Forward","skillLevel":2,
          "rating":null,"reliability":null},"appliedAt":"2026-12-04T11:00:00+00:00"},
         {"id":"{{{BurakInvitation}}}","type":"Invitation","player":{"displayName":"Burak S.","position":"Midfielder","skillLevel":3,
          "rating":null,"reliability":null},"appliedAt":"2026-12-04T09:00:00+00:00"}]
        """;

    [Fact]
    public void ApplicationsAndSentInvitations_AreSeparate_WithTheApplicantsSummary()
    {
        var page = OpenManage();

        page.WaitForAssertion(() => Assert.Equal("Cevabını bekleyen başvurular (2)", page.Find(".applications .section-title").TextContent));
        Assert.Equal(["Emre D.", "Can T."], page.FindAll(".requests .request-name").Select(n => n.TextContent));
        Assert.Equal("Defans · Seviye 4/5 · Puan 4,2 (5) · Son 10 maçın 9 tanesine geldi", page.Find(".requests li .muted").TextContent);
        Assert.Equal("Gönderdiğin davetler (1)", page.FindAll(".invite .list-title")[0].TextContent);
        Assert.Contains("Burak S.", page.Find(".sent li").TextContent);
        Assert.Equal("Boş yer kadar davet gönderebilirsin: 1 davet hakkın kaldı.", page.Find(".invite > .hint").TextContent); // 2 boş − 1 davet
    }

    [Fact]
    public void TheSectionChips_CountTheApplications_AndMoveFocusToTheirSection()
    {
        // Karar 3A (Dilim 15): her şey aynı sayfada; çip bölüme götürür (odak oraya, tarayıcı kaydırır), adres değişmez.
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);
        var page = OpenManage();
        page.WaitForElement(".jump");
        var url = Navigation.Uri;

        Assert.Equal(["Başvurular 2", "Davet et", "Ayarlar"], page.FindAll(".jump button").Select(b => b.TextContent));
        page.Find("[data-jump=settings]").Click();

        Assert.Single(JSInterop.Invocations, i => i.Identifier == "Blazor._internal.domWrapper.focus");
        Assert.Equal(url, Navigation.Uri);
        Assert.Equal(["Başvurular 2", "Davet et", "Ayarlar"], page.FindAll(".jump button").Select(b => b.TextContent));
    }

    [Fact]
    public void AFullMatch_KeepsTheApplications_AndSaysRoomIsNeededFirst()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Full", missing: 0));

        var page = OpenManage();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".requests [data-accept]").Count));
        Assert.StartsWith("Maç dolu: kabul etmek için önce yer açılmalı", page.Find(".applications .hint").TextContent);
    }

    [Fact]
    public void ANonOrganizer_IsToldSo_AndNoListIsAsked()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Participant", "Open", missing: 2));

        var page = OpenManage();

        page.WaitForAssertion(() => Assert.Equal("Bu maçı yalnızca organizatörü yönetebilir.", page.Find(".empty-title").TextContent));
        Assert.DoesNotContain(Requests, Api.Routes);
        Assert.DoesNotContain(Teammates, Api.Routes);
    }

    [Fact]
    public void Accept_IsSentAtOnce_ThenEverythingIsReadAgain()
    {
        Api.On($"POST api/matches/{MatchId}/requests/{EmreRequest}/accept", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        page.WaitForElement(".requests");

        page.Find($"li[data-request='{EmreRequest}'] [data-accept]").Click();

        page.WaitForAssertion(() => Assert.Equal("Emre D. kadroya alındı.", page.Find(".notice").TextContent));
        Assert.Equal(2, Api.Routes.Count(r => r == Requests));
        Assert.Equal(2, Api.Routes.Count(r => r == Detail));
    }

    [Fact]
    public void Reject_AsksFirst_GiveUpSendsNothing_ConfirmSendsTheRejection()
    {
        var reject = $"POST api/matches/{MatchId}/requests/{CanRequest}/reject";
        Api.On(reject, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        page.WaitForElement(".requests");

        page.Find($"li[data-request='{CanRequest}'] [data-reject]").Click();
        Assert.Equal("Can T. reddedilsin mi?", page.Find("#reject-title").TextContent);
        page.Find(".sheet .secondary").Click();
        Assert.Empty(page.FindAll(".sheet"));
        Assert.DoesNotContain(reject, Api.Routes);

        page.Find($"li[data-request='{CanRequest}'] [data-reject]").Click();
        page.Find(".sheet .danger").Click();

        page.WaitForAssertion(() => Assert.Equal("Can T. reddedildi.", page.Find(".notice").TextContent));
        Assert.Single(Api.Routes, r => r == reject);
    }

    [Fact]
    public void WithdrawingAnInvitation_SendsWithdraw()
    {
        var withdraw = $"POST api/matches/{MatchId}/requests/{BurakInvitation}/withdraw";
        Api.On(withdraw, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        page.WaitForElement(".sent");

        page.Find(".sent [data-withdraw]").Click();

        page.WaitForAssertion(() => Assert.Equal("Burak S. davetini geri aldın.", page.Find(".notice").TextContent));
        Assert.Single(Api.Routes, r => r == withdraw);
    }

    [Fact]
    public void InvitingByCode_ShowsWhoItIs_ThenSendsTheCode_AndClearsTheBox()
    {
        Api.On("GET api/players/by-code/HS-7K2Q-9MXA", HttpStatusCode.OK,
            $$"""{"playerId":"{{Guid.NewGuid()}}","displayName":"Selin E.","position":"Forward"}""");
        Api.On($"POST api/matches/{MatchId}/invitations", HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        var page = OpenManage();
        ShowPool(page, "code");

        page.Find("#invite-code").Input(" HS-7K2Q-9MXA ");
        page.Find(".invite form").Submit();
        page.WaitForAssertion(() => Assert.Equal("Selin E. · Forvet", page.Find(".found span").TextContent));
        Assert.DoesNotContain($"POST api/matches/{MatchId}/invitations", Api.Routes); // önce kim olduğunu gör

        page.Find("[data-invite-code]").Click();

        page.WaitForAssertion(() => Assert.Equal("Selin E. davet edildi.", page.Find(".notice").TextContent));
        Assert.Equal("""{"playerCode":"HS-7K2Q-9MXA"}""", Api.Requests.Single(r => r.Route == $"POST api/matches/{MatchId}/invitations").Body);
        Assert.Empty(page.FindAll(".found"));
        Assert.Equal("", page.Find("#invite-code").GetAttribute("value"));
    }

    [Fact]
    public void AnUnknownCode_SaysSo_InTurkish_AndShowsNoOne()
    {
        Api.On("GET api/players/by-code/HS-0000-0000", () => FakeApi.Problem(HttpStatusCode.NotFound, "player.not_found"));
        var page = OpenManage();
        ShowPool(page, "code");

        page.Find("#invite-code").Input("HS-0000-0000");
        page.Find(".invite form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Bu koda sahip bir oyuncu yok.", page.Find(".invite .form-error").TextContent));
        Assert.Empty(page.FindAll(".found"));
    }

    [Fact]
    public void ALookupThatAnswersAfterTheCodeChanged_IsIgnored()
    {
        var slow = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync("GET api/players/by-code/HS-AAAA-AAAA", () => slow.Task);
        var page = OpenManage();
        ShowPool(page, "code");
        page.Find("#invite-code").Input("HS-AAAA-AAAA");
        page.Find(".invite form").Submit();

        page.Find("#invite-code").Input("HS-BBBB-BBBB"); // Ahmet kodu düzeltti; ilk sorgunun cevabı geç geliyor
        var renders = page.RenderCount;
        slow.SetResult(FakeApi.Json(HttpStatusCode.OK, $$"""{"playerId":"{{Guid.NewGuid()}}","displayName":"Ali T.","position":"Forward"}"""));
        page.WaitForAssertion(() => Assert.True(page.RenderCount > renders));

        Assert.Empty(page.FindAll(".found")); // A'nın sahibi B'nin sahibiymiş gibi gösterilmez
    }

    [Fact]
    public void TheTeammates_ComeFromTheMatchsSuggestions_WithTheirReason()
    {
        // Dilim 20: liste maça özel (sıra ve gerekçe sunucudan); genel "birlikte oynadıklarım" artık istenmez.
        var page = OpenManage();
        ShowPool(page, "teammates");

        Assert.Equal("Kaleci lazım", page.Find(".teammates [data-reason='GoalkeeperNeeded']").TextContent);
        Assert.DoesNotContain("GET api/me/teammates", Api.Routes);
        Assert.Contains("bu maça uygun olan üstte", page.Find(".invite").TextContent);
    }

    [Fact]
    public void InvitingATeammate_SendsTheirId()
    {
        Api.On($"POST api/matches/{MatchId}/invitations", HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        var page = OpenManage();
        ShowPool(page, "teammates");

        page.Find($"[data-invite-teammate='{MertId}']").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K. davet edildi.", page.Find(".notice").TextContent));
        // Dilim 20: bu liste maçın davet önerisi; kaynak ölçüm için gider.
        Assert.Equal($$"""{"playerId":"{{MertId}}","source":"Suggestion"}""", Api.Requests.Single(r => r.Route.StartsWith("POST", StringComparison.Ordinal)).Body);
    }

    [Fact]
    public void ARefusal_IsShownInTheOrganizersWords()
    {
        Api.On($"POST api/matches/{MatchId}/invitations", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.already_participant"));
        var page = OpenManage();
        ShowPool(page, "teammates");

        page.Find($"[data-invite-teammate='{MertId}']").Click();

        page.WaitForAssertion(() => Assert.Equal("Bu oyuncu zaten kadroda.", page.Find(".error-box p").TextContent)); // "Zaten kadrodasın" değil
    }

    [Fact]
    public void ADoubleTap_SendsOneAccept()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        var accept = $"POST api/matches/{MatchId}/requests/{EmreRequest}/accept";
        Api.OnAsync(accept, () => answer.Task);
        var page = OpenManage();
        page.WaitForElement(".requests");

        page.Find($"li[data-request='{EmreRequest}'] [data-accept]").Click();
        Assert.True(page.Find($"li[data-request='{EmreRequest}'] [data-accept]").HasAttribute("disabled")); // görünen koruma
        page.Find($"li[data-request='{EmreRequest}'] [data-accept]").Click(); // bUnit kilitli düğmeye de basar: gizli koruma (busy) durdurmalı
        answer.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));

        page.WaitForAssertion(() => Assert.Single(Api.Routes, r => r == accept));
    }

    [Fact]
    public void WhenOneListFails_TheWholeScreenSaysTryAgain_NotAnEmptyList()
    {
        Api.On(Teammates, () => FakeApi.Problem(HttpStatusCode.InternalServerError, "system.unexpected"));

        var page = OpenManage();

        page.WaitForElement(".error-box");
        Assert.Empty(page.FindAll(".applications")); // "Bekleyen başvuru yok" sanılmaz
    }

    [Fact]
    public void NoInvitationsLeft_SaysWhy()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Open", missing: 1));

        var page = OpenManage();

        page.WaitForAssertion(() => Assert.StartsWith("Davet hakkın kalmadı", page.Find(".invite > .hint").TextContent));
    }

    // ---- maç ayarları, tamamlama, yoklama (commit 4) ----

    [Fact]
    public void Capacity_StartsFromTheCurrentNumbers_AndSendsBoth()
    {
        Api.On($"PUT api/matches/{MatchId}/capacity", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        page.WaitForElement("[data-edit-capacity]");
        Assert.Equal("7'ye 7 · 2 kişiyi sen getiriyorsun", page.Find(".settings-row span").TextContent);

        page.Find("[data-edit-capacity]").Click();
        Assert.Equal(("7", 2), (page.Find("#team-size").GetAttribute("value"), page.FindAll(".guest-row").Count));
        page.Find("#team-size").Change("8");
        page.Find(".settings form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Kişi sayısı güncellendi.", page.Find(".notice").TextContent));
        Assert.Equal("""{"teamSize":8,"guests":[{"id":null,"name":null,"position":null},{"id":null,"name":null,"position":null}]}""",
            Api.Requests.Single(r => r.Route.StartsWith("PUT", StringComparison.Ordinal)).Body);
        Assert.Empty(page.FindAll(".settings form"));
    }

    [Fact]
    public void Guests_KeepTheirIds_AndTheOneTakenOutIsNotSent() // Dilim 17, G6
    {
        Api.On($"GET api/matches/{MatchId}/roster", HttpStatusCode.OK, """
            {"players":[{"displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"isMe":true,"phone":null}],"externalPlayerCount":2,
             "guests":[{"id":"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","displayName":"Eren E.","position":"Goalkeeper"},
                       {"id":"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb","displayName":null,"position":null}]}
            """);
        Api.On($"PUT api/matches/{MatchId}/capacity", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        page.WaitForElement("[data-edit-capacity]");
        page.Find("[data-edit-capacity]").Click();

        Assert.Equal("Eren E.", page.Find("#guest-0").GetAttribute("value"));
        page.FindAll("[data-guest-remove]")[1].Click();
        page.Find(".settings form").Submit();

        page.WaitForAssertion(() => Assert.Equal(
            """{"teamSize":7,"guests":[{"id":"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa","name":"Eren E.","position":"Goalkeeper"}]}""",
            Api.Requests.Single(r => r.Route.StartsWith("PUT", StringComparison.Ordinal)).Body));
    }

    [Fact]
    public void ARefusedCapacity_KeepsTheFormOpen_WithTheReason()
    {
        Api.On($"PUT api/matches/{MatchId}/capacity", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.capacity_exceeded"));
        var page = OpenManage();
        page.WaitForElement("[data-edit-capacity]");

        page.Find("[data-edit-capacity]").Click();
        page.Find("#team-size").Change("2");
        page.Find(".settings form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Kadroda bundan fazla kişi var; kişi sayısı bu kadar küçülemez.", page.Find(".error-box p").TextContent));
        Assert.Single(page.FindAll(".settings form"));
    }

    [Fact]
    public void Cancel_AsksFirst_ThenTheScreenFollowsTheServer()
    {
        var cancel = $"POST api/matches/{MatchId}/cancel";
        Api.On(cancel, () =>
        {
            Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Cancelled", missing: 2));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        var page = OpenManage();
        page.WaitForElement("[data-cancel]");

        page.Find("[data-cancel]").Click();
        page.Find(".sheet .secondary").Click();
        Assert.DoesNotContain(cancel, Api.Routes);

        page.Find("[data-cancel]").Click();
        page.Find(".sheet .danger").Click();

        page.WaitForAssertion(() => Assert.Contains("Bu maç iptal edildi.", page.Markup));
        Assert.Empty(page.FindAll("[data-cancel]"));
    }

    [Fact]
    public void Completing_AsksFirst_ThenOpensTheAttendance()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Started", missing: 0));
        Api.On($"POST api/matches/{MatchId}/complete", () =>
        {
            Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Completed", missing: 0));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        Api.On(Attendance, HttpStatusCode.OK, AttendanceJson(editableUntil: "2026-12-06T12:00:00+00:00", mert: "NotRecorded"));
        var page = OpenManage();
        page.WaitForElement("[data-complete]");
        Assert.DoesNotContain(Requests, Api.Routes); // başlamış maçta istek listesi istenmez

        page.Find("[data-complete]").Click();
        Assert.Equal("Maç oynandı mı?", page.Find("#complete-title").TextContent);
        page.Find(".sheet .primary").Click();

        page.WaitForAssertion(() => Assert.Equal("Yoklama", page.Find(".attendance .section-title").TextContent));
        Assert.Equal("Maç tamamlandı. Şimdi kimin geldiğini işaretle.", page.Find(".notice").TextContent);
    }

    [Fact]
    public void Attendance_EachTapSendsOnePlayer_AndTheOrganizerRowHasNoButtons()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Completed", missing: 0));
        Api.On(Attendance, HttpStatusCode.OK, AttendanceJson(editableUntil: "2026-12-06T12:00:00+00:00", mert: "Present"));
        Api.On($"PUT api/matches/{MatchId}/attendance", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        page.WaitForElement(".attendance-list");

        Assert.Empty(page.FindAll("li:first-child button")); // Ahmet: tamamlayınca "geldi"
        Assert.Equal("true", page.Find($"li[data-player='{MertId}'] [data-present]").GetAttribute("aria-pressed"));
        page.Find($"li[data-player='{MertId}'] [data-absent]").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K.: gelmedi.", page.Find(".notice").TextContent));
        Assert.Equal($$"""{"entries":[{"playerId":"{{MertId}}","attendance":"Absent"}]}""",
            Api.Requests.Single(r => r.Route.StartsWith("PUT", StringComparison.Ordinal)).Body);

        // "Geldi" de kendi değerini gönderir (Dilim 15: bölüm bileşene taşındı, iki düğme karışmasın).
        page.Find($"li[data-player='{MertId}'] [data-present]").Click();
        page.WaitForAssertion(() => Assert.Equal("Mert K.: geldi.", page.Find(".notice").TextContent));
        Assert.Equal($$"""{"entries":[{"playerId":"{{MertId}}","attendance":"Present"}]}""",
            Api.Requests.Last(r => r.Route.StartsWith("PUT", StringComparison.Ordinal)).Body);
    }

    [Fact]
    public void AfterTheAttendanceWindow_TheListIsReadOnly()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Completed", missing: 0));
        Api.On(Attendance, HttpStatusCode.OK, AttendanceJson(editableUntil: "2026-12-04T11:59:59+00:00", mert: "Absent")); // saat 12:00

        var page = OpenManage();

        page.WaitForAssertion(() => Assert.Equal("Yoklama süresi doldu; artık değiştirilemez.", page.Find(".attendance .hint").TextContent));
        Assert.Empty(page.FindAll(".attendance-list button"));
        Assert.Equal("Gelmedi", page.Find($"li[data-player='{MertId}'] > .muted").TextContent);
    }

    [Fact]
    public void AMatchWithoutResult_SaysWhy()
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "WithoutResult", missing: 0));

        var page = OpenManage();

        page.WaitForAssertion(() => Assert.Contains("Maç 7 gün içinde tamamlanmadı; sonuçsuz kaldı.", page.Markup));
    }

    private static string AttendanceJson(string editableUntil, string mert) => $$$"""
        {"editableUntil":"{{{editableUntil}}}","players":[
          {"playerId":"{{{Guid.NewGuid()}}}","displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"attendance":"Present"},
          {"playerId":"{{{MertId}}}","displayName":"Mert K.","position":"Goalkeeper","isOrganizer":false,"attendance":"{{{mert}}}"}]}
        """;

    // ---- Takım dengeleme (Dilim 18, 18-V A) ----

    private static readonly string BalanceRoute = $"POST api/matches/{MatchId}/lineup/balance-preview";

    /// <summary>
    /// Önerinin sahası: Ahmet B'nin kalesine, Mert A'nın kalesine geçer (2 kişi takım değiştirir). Önerinin kadrosu başka sırada
    /// (Mert önce): yerler onun sırasını taşır, "Uygula" eski kadronun sırasını kullanırsa yanlış kişiyi yerleştirir.
    /// </summary>
    private static string PreviewJson(string? guestsField = null, string? balance = null) => $$$"""
        {"roster":{"players":[{"displayName":"Mert K.","position":"Goalkeeper","isOrganizer":false,"isMe":false,"phone":null,"playerId":"{{{MertId}}}"},
                    {"displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"isMe":true,"phone":null,"playerId":"{{{AhmetId}}}"}],
         "externalPlayerCount":1,{{{guestsField ?? ""}}}
         "lineup":{"hasOpponent":false,"isManual":true,"formations":["2-1-1","1-2-1","1-1-2"],"teams":[
           {"team":"A","formation":"2-1-1","slots":[{"line":"Goalkeeper","player":0,"external":false},{"line":"Defender","player":null,"external":false},
             {"line":"Defender","player":null,"external":false},{"line":"Midfielder","player":null,"external":true,"guest":0},{"line":"Forward","player":null,"external":false}]},
           {"team":"B","formation":"1-2-1","slots":[{"line":"Goalkeeper","player":1,"external":false},{"line":"Defender","player":null,"external":false},
             {"line":"Midfielder","player":null,"external":false},{"line":"Midfielder","player":null,"external":false},{"line":"Forward","player":null,"external":false}]}]}},
         "differencePercent":4,"goalkeepersA":1,"goalkeepersB":1,"moved":2{{{(balance is null ? "" : $",\"balance\":{balance}")}}}}
        """;

    private static readonly string ScoreRoute = $"POST api/matches/{MatchId}/lineup/balance-score";

    /// <summary>Dilim 25: puan ve beş ölçüt; <paramref name="fit"/> pozisyon uyumu (elle değişince düşen).</summary>
    private static string ScoreJson(int total, int fit) => $$$"""
        {"total":{{{total}}},"criteria":[{"criterion":"Strength","weight":5,"score":96},{"criterion":"PositionFit","weight":4,"score":{{{fit}}}},
          {"criterion":"LineMatchup","weight":3,"score":90},{"criterion":"AttributeBalance","weight":2,"score":85},{"criterion":"Variety","weight":1,"score":70}]}
        """;

    [Fact]
    public void Balance_ShowsTheScore_AndTheFiveCriteriaOnTap()
    {
        Api.On(BalanceRoute, HttpStatusCode.OK, PreviewJson(balance: ScoreJson(88, 80)));
        var page = OpenLineup();

        page.Find("[data-balance]").Click();

        page.WaitForElement("[data-balance-score]");
        Assert.Equal("Denge 88 / 100 ▾", page.Find("[data-balance-score]").TextContent.Trim());
        Assert.Equal("false", page.Find("[data-balance-score]").GetAttribute("aria-expanded"));
        Assert.Empty(page.FindAll(".balance-criteria"));

        page.Find("[data-balance-score]").Click();

        Assert.Equal("true", page.Find("[data-balance-score]").GetAttribute("aria-expanded"));
        Assert.Equal(
            ["Güç dengesi 96", "Pozisyon uyumu 80", "Hat eşleşmesi 90", "Özellik dengesi 85", "Çeşitlilik 70"],
            page.FindAll(".balance-criteria li").Select(li => string.Join(" ", li.QuerySelectorAll("span:not(.drop)").Select(x => x.TextContent.Trim()))));
        Assert.Empty(page.FindAll("[data-dropped]"));
        Assert.DoesNotContain(Api.Requests, r => r.Route == ScoreRoute); // öneri kendi puanıyla gelir
    }

    [Fact]
    public void AManualChange_RescoresTheDraft_AndMarksWhatDropped()
    {
        Api.On(BalanceRoute, HttpStatusCode.OK, PreviewJson(balance: ScoreJson(88, 80)));
        Api.On(ScoreRoute, HttpStatusCode.OK, ScoreJson(81, 55));
        var page = OpenLineup();
        page.Find("[data-balance]").Click();
        page.WaitForElement("[data-balance-score]");
        page.Find("[data-balance-score]").Click();

        page.Find("[data-slot='A:0']").Click(); // yalnızca seçmek: taslak değişmedi, puan istenmez
        Assert.DoesNotContain(Api.Requests, r => r.Route == ScoreRoute);
        page.Find("[data-slot='A:1']").Click(); // Mert kaleden defansa

        page.WaitForAssertion(() => Assert.Equal("Denge 81 / 100 ▴", page.Find("[data-balance-score]").TextContent.Trim()));
        Assert.Equal(["PositionFit"], page.FindAll("[data-dropped]").Select(d => d.Closest("li")!.GetAttribute("data-criterion")));
        using var body = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == ScoreRoute).Body!);
        Assert.Equal(("2-1-1", "1-2-1"), (body.RootElement.GetProperty("formationA").GetString(), body.RootElement.GetProperty("formationB").GetString()));
        Assert.Contains($"{MertId} A Defender 0", body.RootElement.GetProperty("placements").EnumerateArray().Select(p =>
            $"{p.GetProperty("playerId").GetGuid()} {p.GetProperty("team").GetString()} {p.GetProperty("line").GetString()} {p.GetProperty("order").GetInt32()}"));
        Assert.Equal(0, body.RootElement.GetProperty("guestLevels").GetArrayLength());
        Assert.Equal("Uygula", page.Find("[data-save]").TextContent); // hâlâ öneri; kaydetmek yine PUT
    }

    [Fact]
    public void Balance_ShowsTheProposalOnThePitch_WithTheStrip_AndApplySendsItWithTheExistingPut()
    {
        Api.On(BalanceRoute, HttpStatusCode.OK, PreviewJson());
        Api.On($"PUT api/matches/{MatchId}/lineup", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenLineup();

        page.Find("[data-balance]").Click();

        page.WaitForElement("[data-balance-strip]");
        Assert.Contains("Öneri · henüz kaydedilmedi", page.Find("[data-balance-strip]").TextContent);
        Assert.Contains("Güç farkı %4 · Her takımda 1 kaleci · Hatlar 2-1-1 / 1-2-1", page.Find("[data-balance-strip]").TextContent);
        Assert.Contains("2 kişi takım değiştiriyor.", page.Find("[data-balance-strip]").TextContent);
        Assert.DoesNotContain("Elle yaptığın düzen", page.Find("[data-balance-strip]").TextContent); // düzen otomatikti
        Assert.Equal("Mert K., Takım 1, kaleci", page.Find("[data-slot='A:0']").GetAttribute("aria-label"));
        Assert.Empty(page.FindAll("[data-balance]"));
        Assert.Empty(page.FindAll("[data-reset]"));
        using (var sent = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == BalanceRoute).Body!))
        {
            Assert.Equal(0, sent.RootElement.GetProperty("guestLevels").GetArrayLength());
        }

        Assert.Equal("Uygula", page.Find("[data-save]").TextContent);
        Assert.False(page.Find("[data-save]").HasAttribute("disabled"));
        page.Find("[data-save]").Click();

        page.WaitForAssertion(() => Assert.Equal("Kadro düzeni kaydedildi.", page.Find(".notice").TextContent));
        using var body = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == $"PUT api/matches/{MatchId}/lineup").Body!);
        Assert.Equal(("2-1-1", "1-2-1"), (body.RootElement.GetProperty("formationA").GetString(), body.RootElement.GetProperty("formationB").GetString()));
        Assert.Equal(
            [$"{MertId} A Goalkeeper 0", $"{AhmetId} B Goalkeeper 0"],
            body.RootElement.GetProperty("placements").EnumerateArray().Select(p =>
                $"{p.GetProperty("playerId").GetGuid()} {p.GetProperty("team").GetString()} {p.GetProperty("line").GetString()} {p.GetProperty("order").GetInt32()}"));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-balance-strip]"))); // yeniden okununca öneri kapandı
    }

    [Fact]
    public void Cancel_GoesBackToTheServersLineup_WithoutSendingAnything()
    {
        Api.On(BalanceRoute, HttpStatusCode.OK, PreviewJson());
        var page = OpenLineup();
        page.Find("[data-balance]").Click();
        page.WaitForElement("[data-balance-strip]");

        page.Find("[data-balance-cancel]").Click();

        Assert.Empty(page.FindAll("[data-balance-strip]"));
        Assert.Equal("Mert K., Takım 2, kaleci", page.Find("[data-slot='B:0']").GetAttribute("aria-label"));
        Assert.True(page.Find("[data-save]").HasAttribute("disabled"));
        Assert.DoesNotContain(Api.Routes, r => r.StartsWith("PUT", StringComparison.Ordinal));
    }

    [Fact]
    public void AManualLineup_IsWarnedAboutInTheStrip()
    {
        Api.On(BalanceRoute, HttpStatusCode.OK, PreviewJson());
        var page = OpenLineup(manual: true);

        page.Find("[data-balance]").Click();

        page.WaitForAssertion(() => Assert.Contains("Elle yaptığın düzen bu öneriyle değişecek.", page.Find("[data-balance-strip]").TextContent));
    }

    [Fact]
    public void AGuestLevel_RecalculatesWithTheLevel_AndTappingItAgainClearsIt()
    {
        var erenId = Guid.Parse("e1e1e1e1-0000-4000-8000-000000000001");
        var guests = $"\"guests\":[{{\"id\":\"{erenId}\",\"displayName\":\"Eren E.\",\"position\":null}}],";
        Api.On(BalanceRoute, HttpStatusCode.OK, PreviewJson(guests));
        var page = OpenLineup();
        page.Find("[data-balance]").Click();
        page.WaitForElement(".guest-levels");
        Assert.Equal("Eren E. seviyesi", page.Find(".level-chips").GetAttribute("aria-label"));

        page.Find("[data-guest-level='0-4']").Click();

        page.WaitForAssertion(() => Assert.Equal(2, Api.Routes.Count(r => r == BalanceRoute)));
        using (var second = System.Text.Json.JsonDocument.Parse(Api.Requests.Where(r => r.Route == BalanceRoute).Last().Body!))
        {
            var level = Assert.Single(second.RootElement.GetProperty("guestLevels").EnumerateArray());
            Assert.Equal((erenId, 4), (level.GetProperty("guestId").GetGuid(), level.GetProperty("level").GetInt32()));
        }

        Assert.Equal("true", page.Find("[data-guest-level='0-4']").GetAttribute("aria-pressed"));

        page.Find("[data-guest-level='0-4']").Click();

        page.WaitForAssertion(() => Assert.Equal(3, Api.Routes.Count(r => r == BalanceRoute)));
        using var third = System.Text.Json.JsonDocument.Parse(Api.Requests.Where(r => r.Route == BalanceRoute).Last().Body!);
        Assert.Equal(0, third.RootElement.GetProperty("guestLevels").GetArrayLength());
        Assert.Equal("false", page.Find("[data-guest-level='0-4']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void ARefusal_IsSaidInTheOrganizersWords()
    {
        Api.On(BalanceRoute, () => FakeApi.Problem(HttpStatusCode.Conflict, "lineup.balance_too_few"));
        var page = OpenLineup();

        page.Find("[data-balance]").Click();

        page.WaitForAssertion(() => Assert.Equal("Dengelemek için kadroda en az iki üye olmalı; +1'ler sayılmaz.", page.Find(".lineup-editor .form-error").TextContent));
        Assert.Empty(page.FindAll("[data-balance-strip]"));
    }

    [Fact]
    public void WithAnOpponent_ThereIsNoBalanceButton()
    {
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson().Replace("\"hasOpponent\":false", "\"hasOpponent\":true", StringComparison.Ordinal));
        JSInterop.SetupVoid("halisahaLineup.attach", _ => true);
        JSInterop.SetupVoid("halisahaLineup.detach", _ => true);
        var page = OpenManage();
        page.WaitForElement(".lineup-editor .hit");

        Assert.Empty(page.FindAll("[data-balance]"));
    }

    // ---- Kadro düzeni (Dilim 16) ----

    private static readonly Guid AhmetId = Guid.Parse("55555555-aaaa-4aaa-8aaa-555555555555");

    /// <summary>5'e 5 karma: A'da kaleci Ahmet (organizatör) ve orta sahada bir dışarıdan; B'de kaleci Mert.</summary>
    private static string LineupRosterJson(bool manual = false) => $$$"""
        {"players":[{"displayName":"Ahmet Y.","position":"Midfielder","isOrganizer":true,"isMe":true,"phone":null,"playerId":"{{{AhmetId}}}"},
                    {"displayName":"Mert K.","position":"Goalkeeper","isOrganizer":false,"isMe":false,"phone":null,"playerId":"{{{MertId}}}"}],
         "externalPlayerCount":1,
         "lineup":{"hasOpponent":false,"isManual":{{{(manual ? "true" : "false")}}},"formations":["2-1-1","1-2-1","1-1-2"],"teams":[
           {"team":"A","formation":"2-1-1","slots":[{"line":"Goalkeeper","player":0,"external":false},{"line":"Defender","player":null,"external":false},
             {"line":"Defender","player":null,"external":false},{"line":"Midfielder","player":null,"external":true},{"line":"Forward","player":null,"external":false}]},
           {"team":"B","formation":"2-1-1","slots":[{"line":"Goalkeeper","player":1,"external":false},{"line":"Defender","player":null,"external":false},
             {"line":"Defender","player":null,"external":false},{"line":"Midfielder","player":null,"external":false},{"line":"Forward","player":null,"external":false}]}]}}
        """;

    private IRenderedComponent<ManageMatch> OpenLineup(bool manual = false)
    {
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson(manual));
        JSInterop.SetupVoid("halisahaLineup.attach", _ => true);
        JSInterop.SetupVoid("halisahaLineup.detach", _ => true);
        var page = OpenManage();
        page.WaitForElement(".lineup-editor .hit");
        return page;
    }

    [Fact]
    public void TheLineupSection_HasAChipAFormationPickerPerTeam_AndAButtonPerPlace()
    {
        var page = OpenLineup();

        Assert.Equal(["Başvurular 2", "Kadro", "Davet et", "Ayarlar"], page.FindAll(".jump button").Select(b => b.TextContent));
        Assert.Equal(["Takım 2", "Takım 1"], page.FindAll(".formation-chips > .muted").Select(l => l.TextContent));
        Assert.Equal(["2-1-1", "2-1-1"], page.FindAll(".formation-chips .chip.on").Select(c => c.TextContent));
        Assert.Equal(10, page.FindAll(".lineup-editor .hit").Count);
        Assert.Equal("Mert K., Takım 2, kaleci", page.Find("[data-slot='B:0']").GetAttribute("aria-label"));
        Assert.True(page.Find("[data-save]").HasAttribute("disabled")); // değişiklik yok
        Assert.Empty(page.FindAll("[data-reset]"));                       // elle düzen yok
        Assert.Single(JSInterop.Invocations, i => i.Identifier == "halisahaLineup.attach");
    }

    [Fact]
    public void TapMert_ThenAnEmptyDefence_ThenSave_SendsTheWholeLineup_AndReloads()
    {
        Api.On($"PUT api/matches/{MatchId}/lineup", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenLineup();

        page.Find("[data-slot='B:0']").Click();
        Assert.Contains("Mert K.", page.Find(".selection").TextContent);
        page.Find("[data-slot='A:2']").Click();
        page.Find("[data-save]").Click();

        page.WaitForAssertion(() => Assert.Equal("Kadro düzeni kaydedildi.", page.Find(".notice").TextContent));
        using var body = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == $"PUT api/matches/{MatchId}/lineup").Body!);
        Assert.Equal(("2-1-1", "2-1-1"), (body.RootElement.GetProperty("formationA").GetString(), body.RootElement.GetProperty("formationB").GetString()));
        Assert.Equal(
            [$"{AhmetId} A Goalkeeper 0", $"{MertId} A Defender 1"],
            body.RootElement.GetProperty("placements").EnumerateArray().Select(p =>
                $"{p.GetProperty("playerId").GetGuid()} {p.GetProperty("team").GetString()} {p.GetProperty("line").GetString()} {p.GetProperty("order").GetInt32()}"));
        Assert.Equal(2, Api.Routes.Count(r => r == Roster)); // kaydedince yeniden okundu
        // Taslak sunucunun (burada değişmemiş) sahasından yeniden kuruldu: Mert yine B'nin kalesinde.
        page.WaitForAssertion(() => Assert.Equal("Mert K., Takım 2, kaleci", page.Find("[data-slot='B:0']").GetAttribute("aria-label")));
    }

    [Fact]
    public void ThePlusOne_IsMovable_AndItsSpotIsSaved() // Dilim 17, "+1" kararı A
    {
        var erenId = Guid.Parse("e1e1e1e1-0000-4000-8000-000000000001");
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson()
            .Replace("\"external\":true}", "\"external\":true,\"guest\":0}", StringComparison.Ordinal)
            .Replace("\"externalPlayerCount\":1,", $"\"externalPlayerCount\":1,\"guests\":[{{\"id\":\"{erenId}\",\"displayName\":\"Eren E.\",\"position\":null}}],", StringComparison.Ordinal));
        Api.On($"PUT api/matches/{MatchId}/lineup", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        JSInterop.SetupVoid("halisahaLineup.attach", _ => true);
        JSInterop.SetupVoid("halisahaLineup.detach", _ => true);
        var page = OpenManage();
        page.WaitForElement(".lineup-editor .hit");

        Assert.Equal("true", page.Find("[data-slot='A:3']").GetAttribute("data-movable"));
        Assert.Equal("Eren E., dışarıdan, Takım 1, orta saha", page.Find("[data-slot='A:3']").GetAttribute("aria-label"));
        page.Find("[data-slot='A:3']").Click();
        Assert.Contains("Eren E.", page.Find(".selection").TextContent);
        Assert.Empty(page.FindAll(".selection [data-remove]")); // +1 kadrodan çıkarılmaz; Ayarlar'dan
        page.Find("[data-slot='A:4']").Click();
        page.Find("[data-save]").Click();

        page.WaitForAssertion(() => Assert.Contains($"PUT api/matches/{MatchId}/lineup", Api.Routes));
        using var body = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == $"PUT api/matches/{MatchId}/lineup").Body!);
        var guest = Assert.Single(body.RootElement.GetProperty("guestPlacements").EnumerateArray());
        Assert.Equal($"{erenId} A Forward 0",
            $"{guest.GetProperty("guestId").GetGuid()} {guest.GetProperty("team").GetString()} {guest.GetProperty("line").GetString()} {guest.GetProperty("order").GetInt32()}");
    }

    [Fact]
    public void ADrop_FromTheBrowser_MovesLikeATap()
    {
        var page = OpenLineup();

        var editor = page.FindComponent<ManageLineup>();
        editor.InvokeAsync(() => editor.Instance.Drop("B:0", "B:3"));

        page.WaitForAssertion(() => Assert.False(page.Find("[data-save]").HasAttribute("disabled")));
        Assert.Equal("Mert K., Takım 2, orta saha", page.Find("[data-slot='B:3']").GetAttribute("aria-label"));
    }

    [Fact]
    public void ChoosingAFormation_RedrawsThatTeam()
    {
        var page = OpenLineup();

        page.FindAll(".formation-chips")[1].QuerySelector("[data-formation='1-1-2']")!.Click();

        Assert.Equal(["2-1-1", "1-1-2"], page.FindAll(".formation-chips .chip.on").Select(c => c.TextContent));
        Assert.False(page.Find("[data-save]").HasAttribute("disabled"));
    }

    [Fact]
    public void RemovingMert_AsksFirst_SaysWhatHappens_ThenSendsTheDelete()
    {
        Api.On($"DELETE api/matches/{MatchId}/participants/{MertId}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenLineup();

        page.Find("[data-slot='B:0']").Click();
        page.Find("[data-remove]").Click();

        Assert.Equal("Mert K. kadrodan çıkarılsın mı?", page.Find("#remove-title").TextContent);
        Assert.Equal(3, page.FindAll(".consequences li").Count);
        Assert.DoesNotContain(Api.Routes, r => r.StartsWith("DELETE", StringComparison.Ordinal)); // onaysız gitmez

        page.Find("[data-confirm-remove]").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K. kadrodan çıkarıldı.", page.Find(".notice").TextContent));
        Assert.Contains($"DELETE api/matches/{MatchId}/participants/{MertId}", Api.Routes);
    }

    [Fact]
    public void TheOrganizer_HasNoRemoveButton_AndAnUnsavedDraftIsMentionedBeforeRemoving()
    {
        var page = OpenLineup();

        page.Find("[data-slot='A:0']").Click(); // Ahmet, organizatör
        Assert.Empty(page.FindAll("[data-remove]"));
        page.Find("[data-slot='A:1']").Click(); // Ahmet defansa: taslak kirli

        page.Find("[data-slot='B:0']").Click();
        page.Find("[data-remove]").Click();

        Assert.Equal(4, page.FindAll(".consequences li").Count);
        Assert.Equal("Kaydetmediğin düzen değişiklikleri silinir.", page.FindAll(".consequences li")[3].TextContent);
    }

    [Fact]
    public void AManualLineup_CanGoBackToAutomatic()
    {
        Api.On($"DELETE api/matches/{MatchId}/lineup", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenLineup(manual: true);

        page.Find("[data-reset]").Click();

        page.WaitForAssertion(() => Assert.Equal("Saha yeniden otomatik dizildi.", page.Find(".notice").TextContent));
        Assert.Contains($"DELETE api/matches/{MatchId}/lineup", Api.Routes);
    }

    [Fact]
    public void ARosterThatChangedMeanwhile_SaysSoInTheOrganizersWords()
    {
        Api.On($"PUT api/matches/{MatchId}/lineup", () => FakeApi.Problem(HttpStatusCode.Conflict, "lineup.roster_changed"));
        var page = OpenLineup();

        page.Find("[data-slot='B:0']").Click();
        page.Find("[data-slot='B:1']").Click();
        page.Find("[data-save]").Click();

        page.WaitForAssertion(() => Assert.Equal(
            "Sen düzenlerken kadro değişti. Saha yeniden yüklendi; düzeni bir daha kaydet.", page.Find(".error-box p").TextContent));
    }

    [Fact]
    public void Invite_OpensOnFriends_AsksForTheFriendsPool_AndInvitesAFriendById()
    {
        // Dilim 26 (A5, V3): Arkadaşlarım varsayılan sekme; aynı uç, ?pool=Friends.
        Api.On($"POST api/matches/{MatchId}/invitations", HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        var page = OpenManage();

        page.WaitForElement($"[data-invite-friend='{MertId}']");
        Assert.Equal("true", page.Find("[data-pool='friends']").GetAttribute("aria-pressed"));
        Assert.Contains("/api/matches/" + MatchId + "/invite-suggestions?pool=Friends", Api.Urls);
        Assert.Empty(page.FindAll("#invite-code"));
        page.Find($"[data-invite-friend='{MertId}']").Click();

        page.WaitForAssertion(() => Assert.Contains($"POST api/matches/{MatchId}/invitations", Api.Routes));
        Assert.Equal($$"""{"playerId":"{{MertId}}","source":"Suggestion"}""", Api.Requests.Last(r => r.Route == $"POST api/matches/{MatchId}/invitations").Body);
    }

    private IRenderedComponent<ManageMatch> OpenManage()
    {
        Navigation.NavigateTo($"/matches/{MatchId}/manage");
        return Render<ManageMatch>(p => p.Add(m => m.MatchId, MatchId));
    }

    internal static string DetailJson(string relation, string state, int missing, string actions = "") => $$$"""
        {"id":"{{{MatchId}}}","type":"Mixed","state":"{{{state}}}","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,"teamSize":7,
         "missingPlayers":{{{missing}}},"description":null,"organizer":{"displayName":"Ahmet Y."},
         "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1","latitude":40.98,"longitude":29.03,"isActive":true,
                  "district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"}},
         "viewer":{"relation":"{{{relation}}}","requestId":null,"actions":[{{{actions}}}]}}
        """;

    // ---- Haftalık maç (Dilim 35) ----

    private static string WithWeekly(string state, bool repeats, bool nextOpened = false) =>
        DetailJson("Organizer", state, missing: 2).TrimEnd()[..^1]
        + $",\"weekly\":{{\"repeats\":{(repeats ? "true" : "false")},\"nextOpened\":{(nextOpened ? "true" : "false")},\"heldSpots\":0,\"askedMe\":false}}}}";

    [Fact]
    public void TheWeeklySwitch_SendsTheChoice_AndSaysWhenTheNextOpens()
    {
        var route = $"PUT api/matches/{MatchId}/weekly";
        Api.On(Detail, HttpStatusCode.OK, WithWeekly("Open", repeats: false));
        Api.On(route, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenManage();
        var box = page.WaitForElement("#weekly");
        Assert.False(box.HasAttribute("checked"));

        Api.On(Detail, HttpStatusCode.OK, WithWeekly("Open", repeats: true));
        box.Change(true);

        page.WaitForAssertion(() => Assert.Contains("Cum 11 Ara · 20:00", page.Find("[data-weekly] .hint").TextContent));
        Assert.Equal("""{"enabled":true}""", Api.Requests.Single(r => r.Route == route).Body);
        Assert.Contains("Maç her hafta tekrarlanacak.", page.Find(".notice").TextContent);
    }

    [Fact]
    public void WhenTheNextMatchIsOpen_TheSwitchIsGone()
    {
        Api.On(Detail, HttpStatusCode.OK, WithWeekly("Started", repeats: false, nextOpened: true));

        var page = OpenManage();

        page.WaitForAssertion(() => Assert.Contains("Haftayanın maçı açıldı", page.Find("[data-weekly]").TextContent));
        Assert.Empty(page.FindAll("#weekly"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellingAWeeklyMatch_SaysTheSeriesGoesOn(bool repeats)
    {
        Api.On(Detail, HttpStatusCode.OK, WithWeekly("Open", repeats));
        var page = OpenManage();

        page.WaitForElement("[data-cancel]").Click();

        Assert.Equal(repeats ? 1 : 0, page.FindAll("[data-weekly-cancel]").Count);
    }

    // ---- Oynanan kadro (Dilim 22, N22-V3 A) ----

    private static readonly string PlayedRoute = $"PUT api/matches/{MatchId}/played-lineup";

    private IRenderedComponent<ManageMatch> OpenPlayed(string source = "Plan", string editableUntil = "2026-12-06T12:00:00+00:00")
    {
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Completed", missing: 0));
        Api.On(Attendance, HttpStatusCode.OK, AttendanceJson(editableUntil, mert: "Present"));
        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson(manual: true).Replace("\"externalPlayerCount\":1,", $"\"externalPlayerCount\":1,\"playedLineup\":\"{source}\",", StringComparison.Ordinal));
        Api.On(PlayedRoute, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        JSInterop.SetupVoid("halisahaLineup.attach", _ => true);
        JSInterop.SetupVoid("halisahaLineup.detach", _ => true);
        var page = OpenManage();
        page.WaitForElement(".attendance-list");
        return page;
    }

    [Fact]
    public void Completed_ShowsThePlayedLineupUnderTheAttendance_AndYesSendsNoBody()
    {
        var page = OpenPlayed();

        page.WaitForAssertion(() => Assert.Equal("Böyle mi oynadınız?", page.Find(".played-lineup .section-title").TextContent));
        Assert.NotNull(page.Find(".played-lineup svg.pitch"));
        page.Find("[data-played-confirm]").Click();

        page.WaitForAssertion(() => Assert.Equal("Kaydedildi: böyle oynadınız.", page.Find(".notice").TextContent));
        Assert.Null(Api.Requests.Single(r => r.Route == PlayedRoute).Body);
    }

    [Fact]
    public void Confirmed_SaysSo_AndOffersOnlyTheCorrection()
    {
        var page = OpenPlayed(source: "OrganizerConfirmed");

        page.WaitForElement(".played-lineup");
        Assert.Contains("Onaylandı", page.Find(".played-lineup .section-title").TextContent);
        Assert.Empty(page.FindAll("[data-played-confirm]"));
        Assert.Single(page.FindAll("[data-played-correct]"));
    }

    [Fact]
    public void Correct_OpensTheEditor_WithoutRemoveOrReset_AndSavesToThePlayedLineup()
    {
        var page = OpenPlayed();
        page.WaitForElement("[data-played-correct]").Click();

        page.WaitForAssertion(() => Assert.Equal("Oynanan kadroyu düzelt", page.Find(".played-editor .section-title").TextContent));
        Assert.Empty(page.FindAll("[data-reset]")); // elle düzen olsa da \"otomatiğe dön\" yok: maç oynandı
        page.Find("[data-slot='B:0']").Click();
        Assert.Empty(page.FindAll("[data-remove]")); // oynanmış maçtan kimse çıkarılmaz
        page.Find("[data-slot='A:2']").Click();
        page.Find("[data-save]").Click();

        page.WaitForAssertion(() => Assert.Equal("Oynanan kadro düzeltildi.", page.Find(".notice").TextContent));
        using var body = System.Text.Json.JsonDocument.Parse(Api.Requests.Single(r => r.Route == PlayedRoute).Body!);
        Assert.Equal(
            [$"{AhmetId} A Goalkeeper 0", $"{MertId} A Defender 1"],
            body.RootElement.GetProperty("placements").EnumerateArray().Select(p =>
                $"{p.GetProperty("playerId").GetGuid()} {p.GetProperty("team").GetString()} {p.GetProperty("line").GetString()} {p.GetProperty("order").GetInt32()}"));
        Assert.DoesNotContain(Api.Requests, r => r.Route == $"PUT api/matches/{MatchId}/lineup");
    }

    [Fact]
    public void Correct_CanBeCancelled()
    {
        var page = OpenPlayed();
        page.WaitForElement("[data-played-correct]").Click();

        page.WaitForElement("[data-played-cancel]").Click();

        page.WaitForElement("[data-played-confirm]");
        Assert.DoesNotContain(Api.Requests, r => r.Route == PlayedRoute);
    }

    [Fact]
    public void AfterTheAttendanceWindow_OrWithoutAPhoto_ThereIsNoCard()
    {
        var closed = OpenPlayed(editableUntil: "2026-12-04T11:59:59+00:00"); // saat 12:00
        closed.WaitForElement(".attendance-list");
        Assert.Empty(closed.FindAll(".played-lineup"));

        Api.On(Roster, HttpStatusCode.OK, LineupRosterJson(manual: true)); // Dilim 22'den önce tamamlanmış: fotoğraf yok
        Api.On(Attendance, HttpStatusCode.OK, AttendanceJson("2026-12-06T12:00:00+00:00", mert: "Present"));
        var old = OpenManage();
        old.WaitForElement(".attendance-list");
        Assert.Empty(old.FindAll(".played-lineup"));
    }

    /// <summary>Dilim 26 (V3): Davet et'te sekme seçilir (varsayılan Arkadaşlarım).</summary>
    private static void ShowPool(IRenderedComponent<ManageMatch> page, string pool)
    {
        page.WaitForElement($"[data-pool='{pool}']").Click();
        page.WaitForElement(pool == "code" ? "#invite-code" : ".teammates");
    }
}
