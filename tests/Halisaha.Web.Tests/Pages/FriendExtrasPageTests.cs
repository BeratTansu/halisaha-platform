using System.Net;
using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Components;
using Halisaha.Web.Layout;
using Halisaha.Web.Matches;
using Halisaha.Web.Pages;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Dilim 26'nın küçük parçaları: kartta "Mert bu maçta" (V5 A), arkadaşlık bildirimlerinin cümlesi ve adresi, sekme rozeti,
/// Engellediklerim, yöneticinin bildirim listesi.
/// </summary>
public sealed class FriendExtrasPageTests : PageTestContext
{
    private static readonly Guid Mert = Guid.Parse("22222222-2222-4222-8222-222222222222");

    [Theory]
    [InlineData(1, "Mert bu maçta")]
    [InlineData(3, "Mert ve 2 arkadaşın bu maçta")]
    public void TheCard_SaysWhichFriendIsIn(int count, string expected)
    {
        var card = Render<MatchCard>(p => p
            .Add(c => c.Id, Guid.NewGuid()).Add(c => c.StartsAt, Clock.GetUtcNow().AddDays(1))
            .Add(c => c.Venue, "Moda").Add(c => c.District, "Kadıköy").Add(c => c.Friends, new FriendsInMatch("Mert K.", count)));

        Assert.Equal(expected, card.Find("[data-friends-in-match]").TextContent.Trim()[2..].Trim());
        Assert.Equal("MK", card.Find("[data-friends-in-match] .avatar").TextContent);
    }

    [Theory]
    [InlineData(11, 3, "3 Kasım'dan beri")]
    [InlineData(12, 14, "14 Aralık'tan beri")]
    [InlineData(9, 1, "1 Eylül'den beri")]
    [InlineData(3, 5, "5 Mart'tan beri")]
    public void Since_UsesTheRightSuffix(int month, int day, string expected) =>
        Assert.Equal(expected, FriendText.Since(new DateTimeOffset(2026, month, day, 12, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void TheCard_WithoutFriends_DrawsNothingExtra()
    {
        var card = Render<MatchCard>(p => p
            .Add(c => c.Id, Guid.NewGuid()).Add(c => c.StartsAt, Clock.GetUtcNow().AddDays(1)).Add(c => c.Venue, "Moda").Add(c => c.District, "Kadıköy"));

        Assert.Empty(card.FindAll("[data-friends-in-match]"));
    }

    [Theory]
    [InlineData(NotificationType.FriendRequestReceived, "Mert K. sana arkadaşlık isteği gönderdi", "/friends?tab=requests")]
    [InlineData(NotificationType.FriendRequestAccepted, "Mert K. arkadaşlık isteğini kabul etti", "/friends/22222222-2222-4222-8222-222222222222")]
    [InlineData(NotificationType.FriendLinkJoined, "Mert K. davet bağlantınla arkadaşın oldu", "/friends/22222222-2222-4222-8222-222222222222")]
    public void FriendNotifications_SayWhatHappened_AndLeadToTheFriend(NotificationType type, string sentence, string href)
    {
        var notification = new Notification(Guid.NewGuid(), type, null, "Mert K.", null, null, Clock.GetUtcNow(), false, Mert);

        Assert.Equal((sentence, href), (NotificationText.Sentence(notification), NotificationText.Href(notification)));
        var row = Render<NotificationRow>(p => p.Add(r => r.Item, notification));
        Assert.Contains("Arkadaşlar", row.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFriendsTab_ShowsOpenRequests()
    {
        SignIn();
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":0,"friendRequests":2}""");
        Navigation.NavigateTo("/search");

        var layout = Render<AppLayout>(p => p.Add(x => x.Body, b => b.AddMarkupContent(0, "<p>sayfa</p>")));

        layout.WaitForAssertion(() => Assert.Equal("2", layout.Find("a[href='/friends'] .bell-count").TextContent));
        Assert.Equal("Arkadaşlar, 2 yeni istek", layout.Find("a[href='/friends']").GetAttribute("aria-label"));
    }

    [Fact]
    public void Blocked_CanBeUnblocked()
    {
        SignIn();
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":0,"friendRequests":0}""");
        Api.On("GET api/me/blocks", HttpStatusCode.OK, $$"""[{"userId":"{{Mert}}","displayName":"Mert K.","blockedAt":"2026-12-03T10:00:00+00:00"}]""");
        Api.On($"DELETE api/me/blocks/{Mert}", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<BlockedPlayers>("/friends/blocked");

        page.WaitForElement($"[data-blocked='{Mert}'] [data-unblock]").Click();

        page.WaitForAssertion(() => Assert.Equal("Mert K. için engel kalktı.", page.Find(".notice").TextContent));
        Assert.Contains($"DELETE api/me/blocks/{Mert}", Api.Routes);
    }

    [Fact]
    public void AdminReports_ListOpenOnes_AndMarkReviewed()
    {
        SignIn();
        var reportId = Guid.NewGuid();
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":0,"friendRequests":0}""");
        Api.On("GET api/admin/reports", HttpStatusCode.OK, $$"""[{"id":"{{reportId}}","reporterName":null,"reportedId":"{{Mert}}","reportedName":"Mert Kaya","reason":"Harassment","note":"hakaret","createdAt":"2026-12-04T11:00:00+00:00","reviewedAt":null}]""");
        Api.On($"POST api/admin/reports/{reportId}/review", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = Open<AdminReports>("/admin/reports");

        page.WaitForElement($"[data-report='{reportId}']");
        Assert.Contains("/api/admin/reports?status=open", Api.Urls);
        Assert.Contains("Taciz ya da hakaret", page.Markup, StringComparison.Ordinal);
        Assert.Contains("Bildiren: silinmiş hesap", page.Markup, StringComparison.Ordinal);
        page.Find("[data-review]").Click();

        page.WaitForAssertion(() => Assert.Contains($"POST api/admin/reports/{reportId}/review", Api.Routes));
    }

    [Fact]
    public void AdminReports_ForAPlayer_IsOneSentence()
    {
        SignIn();
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":0,"friendRequests":0}""");
        Api.On("GET api/admin/reports", () => FakeApi.Problem(HttpStatusCode.Forbidden, "auth.forbidden"));

        var page = Open<AdminReports>("/admin/reports");

        page.WaitForAssertion(() => Assert.Contains("Bu sayfa yalnızca yöneticiler için.", page.Markup, StringComparison.Ordinal));
    }
}
