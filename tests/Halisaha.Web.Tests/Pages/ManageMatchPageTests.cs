using System.Net;
using Bunit;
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
    private const string Teammates = "GET api/me/teammates";

    public ManageMatchPageTests()
    {
        SignIn();
        Api.On(Detail, HttpStatusCode.OK, DetailJson("Organizer", "Open", missing: 2));
        Api.On(Requests, HttpStatusCode.OK, RequestsJson);
        Api.On(Teammates, HttpStatusCode.OK, $$"""[{"playerId":"{{MertId}}","displayName":"Mert K.","position":"Goalkeeper","matchesTogether":3,"lastPlayedAt":"2026-11-28T17:00:00+00:00"}]""");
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
        Assert.Equal("Gönderdiğin davetler (1)", page.FindAll(".invite .list-title")[1].TextContent);
        Assert.Contains("Burak S.", page.Find(".sent li").TextContent);
        Assert.Equal("Boş yer kadar davet gönderebilirsin: 1 davet hakkın kaldı.", page.Find(".invite > .hint").TextContent); // 2 boş − 1 davet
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
        page.WaitForElement("#invite-code");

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
        page.WaitForElement("#invite-code");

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
        page.WaitForElement("#invite-code");
        page.Find("#invite-code").Input("HS-AAAA-AAAA");
        page.Find(".invite form").Submit();

        page.Find("#invite-code").Input("HS-BBBB-BBBB"); // Ahmet kodu düzeltti; ilk sorgunun cevabı geç geliyor
        var renders = page.RenderCount;
        slow.SetResult(FakeApi.Json(HttpStatusCode.OK, $$"""{"playerId":"{{Guid.NewGuid()}}","displayName":"Ali T.","position":"Forward"}"""));
        page.WaitForAssertion(() => Assert.True(page.RenderCount > renders));

        Assert.Empty(page.FindAll(".found")); // A'nın sahibi B'nin sahibiymiş gibi gösterilmez
    }

    [Fact]
    public void InvitingATeammate_SendsTheirId()
    {
        Api.On($"POST api/matches/{MatchId}/invitations", HttpStatusCode.Created, $$"""{"id":"{{Guid.NewGuid()}}"}""");
        var page = OpenManage();
        page.WaitForElement(".teammates");

        page.Find($"[data-invite-teammate='{MertId}']").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K. davet edildi.", page.Find(".notice").TextContent));
        Assert.Equal($$"""{"playerId":"{{MertId}}"}""", Api.Requests.Single(r => r.Route.StartsWith("POST", StringComparison.Ordinal)).Body);
    }

    [Fact]
    public void ARefusal_IsShownInTheOrganizersWords()
    {
        Api.On($"POST api/matches/{MatchId}/invitations", () => FakeApi.Problem(HttpStatusCode.Conflict, "match.already_participant"));
        var page = OpenManage();
        page.WaitForElement(".teammates");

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

    private IRenderedComponent<ManageMatch> OpenManage()
    {
        Navigation.NavigateTo($"/matches/{MatchId}/manage");
        return Render<ManageMatch>(p => p.Add(m => m.MatchId, MatchId));
    }

    internal static string DetailJson(string relation, string state, int missing, string actions = "") => $$$"""
        {"id":"{{{MatchId}}}","type":"Mixed","state":"{{{state}}}","startsAt":"2026-12-04T17:00:00+00:00","capacity":14,
         "missingPlayers":{{{missing}}},"description":null,"organizer":{"displayName":"Ahmet Y."},
         "venue":{"id":7,"name":"Arena Halısaha","address":"Moda Cd. No: 1","latitude":40.98,"longitude":29.03,"isActive":true,
                  "district":{"id":439,"name":"Kadıköy"},"province":{"id":34,"name":"İstanbul"}},
         "viewer":{"relation":"{{{relation}}}","requestId":null,"actions":[{{{actions}}}]}}
        """;
}
