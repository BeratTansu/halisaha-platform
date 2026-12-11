using System.Net;
using Bunit;
using Halisaha.Web.Pages;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Bildirimler sayfası (Dilim 21): okunmamışlar "Yeni"de, okunmuşlar "Daha önce"de; açılınca listedeki en yenisine kadar okundu
/// denir (sonradan gelen okunmamış kalır), hepsi okunmuşsa hiç denmez; satır maça (yeni başvuru: Yönet'e) götürür; boş ve hata.
/// Saat: Cuma 4 Aralık 2026, 12:00 UTC.
/// </summary>
public sealed class NotificationsPageTests : PageTestContext
{
    private const string List = "GET api/me/notifications";
    private const string Read = "POST api/me/notifications/read";
    private const string UnreadCount = "GET api/me/notifications/unread-count";
    private static readonly Guid MatchId = Guid.Parse("7b7b7b7b-1111-4c4c-9d9d-121212121212");

    public NotificationsPageTests()
    {
        SignIn();
        Api.On(Read, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On(UnreadCount, HttpStatusCode.OK, """{"count":0}""");
    }

    private static string Item(string type, string actor, string createdAt, bool isRead, string venue = "Moda Halısaha") =>
        $$"""{"id":"{{Guid.NewGuid()}}","type":"{{type}}","matchId":"{{MatchId}}","actorName":"{{actor}}","matchStartsAt":"2026-12-05T17:00:00+00:00","venueName":"{{venue}}","createdAt":"{{createdAt}}","isRead":{{(isRead ? "true" : "false")}}}""";

    [Fact]
    public void UnreadAreNew_ReadAreEarlier_EachWithSentenceMatchAndAge()
    {
        Api.On(List, HttpStatusCode.OK, $"[{Item("ApplicationAccepted", "Ahmet Y.", "2026-12-04T11:55:00+00:00", false)},{Item("MatchCancelled", "Ahmet Y.", "2026-12-04T09:00:00+00:00", false, "Göztepe Arena")},{Item("PlayerLeft", "Emre D.", "2026-12-03T08:00:00+00:00", true)}]");

        var page = Render<Notifications>();

        page.WaitForAssertion(() => Assert.Equal(3, page.FindAll("a.notification").Count));
        Assert.Equal(["Yeni · 2", "Daha önce"], page.FindAll(".list-title").Select(h => h.TextContent));
        Assert.Equal(
            [
                "Ahmet Y. başvurunu kabul etti|Yarın 20:00 · Moda Halısaha|5 dk|unread",
                "Maç iptal edildi|Yarın 20:00 · Göztepe Arena|3 sa|unread",
                "Emre D. maçından ayrıldı|Yarın 20:00 · Moda Halısaha|dün|",
            ],
            page.FindAll("a.notification").Select(a =>
                $"{a.QuerySelector(".notification-text")!.TextContent}|{a.QuerySelector(".notification-main .muted")!.TextContent}|{a.QuerySelector(".notification-age")!.TextContent}|{(a.ClassList.Contains("unread") ? "unread" : "")}"));
        Assert.Equal(["ok", "bad", "warn"], page.FindAll(".dot").Select(d => d.ClassList.Last()));
    }

    [Fact]
    public void Opening_MarksReadUpToTheNewestShown_ThenRefreshesTheBell()
    {
        Api.On(List, HttpStatusCode.OK, $"[{Item("InvitationReceived", "Mert K.", "2026-12-04T11:00:00+00:00", false)},{Item("ApplicationRejected", "Can T.", "2026-12-02T11:00:00+00:00", true)}]");

        var page = Render<Notifications>();

        page.WaitForAssertion(() => Assert.Contains(UnreadCount, Api.Routes));
        Assert.Equal("""{"upTo":"2026-12-04T11:00:00+00:00"}""", Assert.Single(Api.Requests, r => r.Route == Read).Body);
        Assert.True(Api.Routes.ToList().IndexOf(Read) < Api.Routes.ToList().LastIndexOf(UnreadCount));
        Assert.Contains("unread", page.Find("a.notification").ClassList); // bu ziyarette vurgulu kalır
    }

    [Fact]
    public void WhenEverythingIsAlreadyRead_NothingIsMarked()
    {
        Api.On(List, HttpStatusCode.OK, $"[{Item("PlayerLeft", "Emre D.", "2026-12-03T08:00:00+00:00", true)}]");

        var page = Render<Notifications>();

        page.WaitForAssertion(() => Assert.Single(page.FindAll("a.notification")));
        Assert.DoesNotContain(Read, Api.Routes);
        Assert.Equal(["Daha önce"], page.FindAll(".list-title").Select(h => h.TextContent));
    }

    [Fact]
    public void ANewApplication_TakesTheOrganizerToManage_OthersToTheMatch()
    {
        Api.On(List, HttpStatusCode.OK, $"[{Item("ApplicationReceived", "Mert K.", "2026-12-04T11:00:00+00:00", false)},{Item("InvitationReceived", "Ahmet Y.", "2026-12-04T10:00:00+00:00", false)}]");

        var page = Render<Notifications>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll("a.notification").Count));
        Assert.Equal([$"/matches/{MatchId}/manage", $"/matches/{MatchId}"], page.FindAll("a.notification").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void Empty_SaysWhatWillAppearHere()
    {
        Api.On(List, HttpStatusCode.OK, "[]");

        var page = Render<Notifications>();

        page.WaitForAssertion(() => Assert.Contains("Bildirimin yok.", page.Markup));
        Assert.DoesNotContain(Read, Api.Routes);
    }

    [Fact]
    public void WhenTheListFails_ItOffersARetry_AndMarksNothing()
    {
        Api.Offline = true;

        var page = Render<Notifications>();

        page.WaitForAssertion(() => Assert.NotNull(page.Find("[role=alert]")));
        Assert.Empty(page.FindAll("a.notification"));
        Assert.DoesNotContain(Read, Api.Routes);
    }
}
