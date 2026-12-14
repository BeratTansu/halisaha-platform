using System.Net;
using Bunit;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Arkadaşlar (Dilim 26, V1 B): liste profile götürür; İstekler'de gelen Kabul/Reddet, gönderilen "Cevap bekliyor" ya da
/// "Sonuçlanmadı"; "+ Ekle" alt sayfası kodla istek ve davet bağlantısı; hatalar Türkçe.
/// </summary>
public sealed class FriendsPageTests : PageTestContext
{
    private const string Friends = "GET api/me/friends";
    private const string Requests = "GET api/me/friend-requests";
    private const string UnreadCount = "GET api/me/notifications/unread-count";
    private static readonly Guid Mert = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Emre = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid RequestId = Guid.Parse("44444444-4444-4444-8444-444444444444");

    public FriendsPageTests()
    {
        SignIn();
        Api.On(UnreadCount, HttpStatusCode.OK, """{"count":0,"friendRequests":1}""");
        Api.On(Friends, HttpStatusCode.OK, $$"""[{"userId":"{{Mert}}","displayName":"Mert K.","position":"Forward","since":"2026-11-03T18:00:00+00:00"}]""");
        Api.On(Requests, HttpStatusCode.OK, $$"""
            {"incoming":[{"id":"{{RequestId}}","senderId":"{{Emre}}","senderName":"Emre D.","senderPosition":"Midfielder","sentAt":"2026-12-04T10:00:00+00:00"}],
             "outgoing":[{"id":"{{Guid.NewGuid()}}","recipientId":"{{Guid.NewGuid()}}","recipientName":"Can T.","recipientPosition":"Defender","sentAt":"2026-12-01T10:00:00+00:00","state":"Unresolved"}]}
            """);
    }

    [Fact]
    public void TheList_LeadsToTheFriendsProfile_AndTheRequestsTabShowsACount()
    {
        var page = Open<Friends>("/friends");

        page.WaitForAssertion(() => Assert.Equal($"/friends/{Mert}", page.Find($"[data-friend='{Mert}']").GetAttribute("href")));
        Assert.Contains("Mert K.", page.Find($"[data-friend='{Mert}']").TextContent);
        Assert.Contains("Forvet", page.Find($"[data-friend='{Mert}']").TextContent);
        Assert.Equal("1", page.Find("[data-tab='requests'] .count-dot").TextContent);
        Assert.Equal("/friends/blocked", page.Find("[data-blocked-link]").GetAttribute("href"));
    }

    [Fact]
    public void Requests_AcceptSendsTheAnswer_AndUnresolvedSaysSoWithoutAWithdraw()
    {
        Api.On($"POST api/me/friend-requests/{RequestId}/accept", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<Friends>("/friends?tab=requests");

        page.WaitForElement($"[data-incoming='{RequestId}']");
        Assert.Equal("Sonuçlanmadı", page.Find("[data-unresolved]").TextContent);
        Assert.Empty(page.FindAll("[data-withdraw]"));
        page.Find($"[data-incoming='{RequestId}'] [data-accept]").Click();

        page.WaitForAssertion(() => Assert.Equal("Emre D. ile arkadaş oldunuz.", page.Find(".notice").TextContent));
        Assert.Contains($"POST api/me/friend-requests/{RequestId}/accept", Api.Routes);
    }

    [Fact]
    public void AddingByCode_SendsTheCode_AndSaysWhoGotIt()
    {
        Api.On("GET api/me/friend-link", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On("POST api/me/friend-requests", HttpStatusCode.Created, $$"""{"requestId":"{{Guid.NewGuid()}}","playerId":"{{Emre}}","displayName":"Emre D.","becameFriends":false}""");
        var page = Open<Friends>("/friends");
        page.WaitForElement("[data-add-friend]").Click();

        page.WaitForElement("#friend-code").Input("HS-7K2Q-9MXA");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("İstek gönderildi: Emre D.", page.Find(".add-friend .notice").TextContent));
        Assert.Equal("""{"code":"HS-7K2Q-9MXA"}""", Api.Requests.Single(r => r.Route == "POST api/me/friend-requests").Body);
    }

    [Fact]
    public void ABlockOrTheWait_IsOneTurkishSentence()
    {
        Api.On("GET api/me/friend-link", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On("POST api/me/friend-requests", () => FakeApi.Problem(HttpStatusCode.Conflict, "friend.request_unavailable"));
        var page = Open<Friends>("/friends");
        page.WaitForElement("[data-add-friend]").Click();

        page.WaitForElement("#friend-code").Input("HS-7K2Q-9MXA");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Equal("Şu an bu oyuncuya istek gönderilemiyor.", page.Find(".add-friend .form-error").TextContent));
    }

    [Fact]
    public void TheInviteLink_IsCreated_AndShownAsAnAddressOfThisSite()
    {
        Api.On("GET api/me/friend-link", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On("POST api/me/friend-link", HttpStatusCode.Created, """{"token":"tok-123","expiresAt":"2026-12-11T12:00:00+00:00","joinedCount":0}""");
        var page = Open<Friends>("/friends");
        page.WaitForElement("[data-add-friend]").Click();

        page.WaitForElement("[data-create-link]").Click();

        page.WaitForAssertion(() => Assert.EndsWith("/f/tok-123", page.Find("[data-link-url]").GetAttribute("value"), StringComparison.Ordinal));
        Assert.Contains("0 kişi katıldı", page.Find("[data-link-info]").TextContent);
    }
}
