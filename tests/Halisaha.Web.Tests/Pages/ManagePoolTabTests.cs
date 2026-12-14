using System.Net;
using System.Text.Json;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Dilim 27 (V2 A): Yönet > Davet et'te dördüncü sekme "Müsait N". Önce "Önerilen"ler, "X lazım" etiketleri; davet kaynağı <c>Pool</c>.
/// Mert'in kalecisiz maçı; havuzda Ahmet (kaleci, önerilen) ve Onur (orta saha).
/// </summary>
public sealed class ManagePoolTabTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f");
    private static readonly Guid Ahmet = Guid.Parse("55555555-aaaa-4aaa-8aaa-555555555555");
    private static readonly Guid Onur = Guid.Parse("66666666-aaaa-4aaa-8aaa-666666666666");
    private static readonly string Pool = $"GET api/matches/{MatchId}/pool-suggestions";
    private static readonly string Invite = $"POST api/matches/{MatchId}/invitations";

    private static readonly string PoolJson = $$"""
        [{"playerId":"{{Ahmet}}","displayName":"Ahmet Y.","positions":["Goalkeeper"],"recommended":true,"reasons":["GoalkeeperNeeded"]},
         {"playerId":"{{Onur}}","displayName":"Onur B.","positions":["Midfielder","Forward"],"recommended":false,"reasons":[]}]
        """;

    public ManagePoolTabTests()
    {
        SignIn();
        Api.On($"GET api/matches/{MatchId}", HttpStatusCode.OK, ManageMatchPageTests.DetailJson("Organizer", "Open", missing: 2));
        Api.On($"GET api/matches/{MatchId}/requests", HttpStatusCode.OK, "[]");
        Api.On($"GET api/matches/{MatchId}/roster", HttpStatusCode.OK,
            """{"players":[{"displayName":"Mert K.","position":"Forward","isOrganizer":true,"isMe":true,"phone":null}],"externalPlayerCount":0}""");
        Api.On($"GET api/matches/{MatchId}/invite-suggestions", HttpStatusCode.OK, "[]");
        Api.On(Pool, HttpStatusCode.OK, PoolJson);
    }

    private IRenderedComponent<ManageMatch> OpenTab()
    {
        Navigation.NavigateTo($"/matches/{MatchId}/manage");
        var page = Render<ManageMatch>(p => p.Add(m => m.MatchId, MatchId));
        page.WaitForElement("[data-pool='available']").Click();
        return page;
    }

    [Fact]
    public void TheTab_CountsThePool_AndShowsTheRecommendedFirst_WithTheLabels()
    {
        var page = OpenTab();

        Assert.Equal(["Arkadaşlarım", "Oynadıklarım", "Müsait 2", "Kodla"], page.FindAll(".invite-tabs .segment").Select(b => b.TextContent));
        var rows = page.FindAll("[data-pool-player]");
        Assert.Equal([Ahmet.ToString(), Onur.ToString()], rows.Select(r => r.GetAttribute("data-pool-player")));
        Assert.Equal("Kaleci", rows[0].QuerySelector(".muted")!.TextContent);
        Assert.Equal(["Önerilen", "Kaleci lazım"], rows[0].QuerySelectorAll(".badge").Select(b => b.TextContent));
        Assert.Equal("Orta saha, Forvet", rows[1].QuerySelector(".muted")!.TextContent);
        Assert.Equal(["Müsait"], rows[1].QuerySelectorAll(".badge").Select(b => b.TextContent));
    }

    [Fact]
    public void Invite_SendsThePoolSource_AndReadsEverythingAgain()
    {
        Api.On(Invite, () => FakeApi.Json(HttpStatusCode.Created, """{"id":"77777777-aaaa-4aaa-8aaa-777777777777"}"""));
        var page = OpenTab();

        page.Find($"[data-invite-pool='{Ahmet}']").Click();

        page.WaitForAssertion(() => Assert.Equal("Ahmet Y. davet edildi.", page.Find(".notice").TextContent));
        using var body = JsonDocument.Parse(Api.Requests.Last(r => r.Route == Invite).Body!);
        Assert.Equal($$"""{"playerId":"{{Ahmet}}","source":"Pool"}""", body.RootElement.GetRawText());
        Assert.Equal(2, Api.Routes.Count(r => r == Pool));
    }

    [Fact]
    public void WhenHeIsNoLongerInThePool_TheOrganizerIsToldSo()
    {
        Api.On(Invite, () => FakeApi.Problem(HttpStatusCode.NotFound, "player.not_found"));
        var page = OpenTab();

        page.Find($"[data-invite-pool='{Ahmet}']").Click();

        page.WaitForAssertion(() => Assert.Contains("Ahmet Y. artık müsait değil; liste yenilendi.", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void TheDailyLimit_HasItsOwnSentence()
    {
        Api.On(Invite, () => FakeApi.Problem(HttpStatusCode.Conflict, "invitation.pool_limit"));
        var page = OpenTab();

        page.Find($"[data-invite-pool='{Onur}']").Click();

        page.WaitForAssertion(() => Assert.Contains("son 24 saatte havuzdan davet gönderdin", page.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void AnEmptyPool_SaysWhoWillAppearHere()
    {
        Api.On(Pool, HttpStatusCode.OK, "[]");
        var page = OpenTab();

        Assert.Equal("Müsait", page.Find("[data-pool='available']").TextContent);
        Assert.NotNull(page.Find("[data-no-available]"));
    }

    [Fact]
    public void IfThePoolCannotBeRead_OnlyThatTabSaysSo()
    {
        Api.On(Pool, () => FakeApi.Problem(HttpStatusCode.TooManyRequests, "system.rate_limited"));
        var page = OpenTab();

        Assert.NotNull(page.Find(".invite .form-error"));
        Assert.Empty(page.FindAll(".error-box"));
    }
}
