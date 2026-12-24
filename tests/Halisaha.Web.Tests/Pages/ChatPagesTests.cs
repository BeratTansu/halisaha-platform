using System.Net;
using Bunit;
using Halisaha.Web.Components;
using Halisaha.Web.Pages;
using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.Pages;

/// <summary>Sohbet ekranları (Dilim 32).</summary>
public sealed class ChatPagesTests : PageTestContext
{
    private static readonly Guid MatchId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid FriendId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private const string MessageId = "cccccccc-0000-0000-0000-000000000003";
    private const string MatchThread = "api/matches/aaaaaaaa-0000-0000-0000-000000000001/messages";
    private const string FriendThread = "api/me/friends/bbbbbbbb-0000-0000-0000-000000000002/messages";

    public ChatPagesTests()
    {
        SignIn();
        JSInterop.SetupVoid("halisahaChat.toEnd", _ => true).SetVoidResult();
        JSInterop.SetupVoid("halisahaChat.watch", _ => true).SetVoidResult();
        JSInterop.SetupVoid("halisahaChat.unwatch", _ => true).SetVoidResult();
        OnScreen(true);
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":1,"friendRequests":0,"messages":2}""");
        Api.On($"POST {MatchThread}", HttpStatusCode.Created, """{"id":"dddddddd-0000-0000-0000-000000000004"}""");
        Api.On($"POST {MatchThread}/read", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On($"POST {FriendThread}/read", () => new HttpResponseMessage(HttpStatusCode.NoContent));
    }

    /// <summary>Sayfa ekranda ve sonu görünüyor mu; tarayıcının cevabı.</summary>
    private void OnScreen(bool visible) => JSInterop.Setup<bool>("halisahaChat.canSee").SetResult(visible);

    private static string Row(int minute, string text, bool mine = false, bool deleted = false, string seenBy = "null", string delivered = "null") => $$"""
        {"id":"00000000-0000-0000-0000-0000000000{{minute:00}}","senderName":"{{(mine ? "Mert K." : "Ahmet Y.")}}","isMine":{{(mine ? "true" : "false")}},"text":"{{text}}","sentAt":"2026-12-04T11:{{minute:00}}:00+00:00","jersey":null,"isDeleted":{{(deleted ? "true" : "false")}},"seenBy":{{seenBy}},"isDelivered":{{delivered}}}
        """;

    private static string ThreadOf(bool hasOlder, params string[] rows) => $$"""
        {"title":"Demo Saha","matchStartsAt":"2026-12-05T18:00:00+00:00","jersey":null,"canWrite":true,"hasOlder":{{(hasOlder ? "true" : "false")}},"messages":[{{string.Join(',', rows)}}]}
        """;

    private void Now(string thread) => Api.On($"GET {MatchThread}", HttpStatusCode.OK, thread);

    private static ChatSignal Signal(ChatChange change, int? minute = null) =>
        new(change, MatchId, null, minute is { } m ? Guid.Parse($"00000000-0000-0000-0000-0000000000{m:00}") : null);

    private int Reads => Api.Routes.Count(r => r == $"GET {MatchThread}");

    private int Marks => Api.Routes.Count(r => r == $"POST {MatchThread}/read");

    private static string Thread(bool canWrite = true, string text = "Sahada buluşalım") => $$"""
        {"title":"Demo Saha","matchStartsAt":"2026-12-05T18:00:00+00:00","jersey":null,"canWrite":{{(canWrite ? "true" : "false")}},"hasOlder":false,"messages":[
          {"id":"{{MessageId}}","senderName":"Ahmet Y.","isMine":false,"text":"{{text}}","sentAt":"2026-12-04T11:00:00+00:00","jersey":null},
          {"id":"eeeeeeee-0000-0000-0000-000000000005","senderName":"Mert K.","isMine":true,"text":"Tamam","sentAt":"2026-12-04T11:01:00+00:00","jersey":null}]}
        """;

    private IRenderedComponent<MatchChat> OpenMatchChat(string thread)
    {
        Api.On($"GET {MatchThread}", HttpStatusCode.OK, thread);
        Navigation.NavigateTo($"/matches/{MatchId}/chat");
        return Render<MatchChat>(p => p.Add(c => c.MatchId, MatchId));
    }

    [Fact]
    public void TheRosterChat_ShowsWhoWroteWhat_AndMarksItRead()
    {
        var page = OpenMatchChat(Thread());

        Assert.Equal(["Sahada buluşalım", "Tamam"], page.FindAll(".bubble-text").Select(b => b.TextContent));
        Assert.Equal("Ahmet Y.", page.Find(".bubble-name").TextContent);
        Assert.Equal("Bugün", page.Find(".chat-day").TextContent);
        Assert.Equal("Yarın 21:00 · Demo Saha", page.Find(".chat-about").TextContent);
        Assert.Single(page.FindAll("[data-more]")); // kendi mesajımda yok
        Assert.Contains("2026-12-04T11:01:00", Api.Requests.Single(r => r.Route == $"POST {MatchThread}/read").Body);
    }

    [Fact]
    public void Markup_IsShownAsText()
    {
        var page = OpenMatchChat(Thread(text: "<img src=x onerror=alert(1)>"));

        Assert.Empty(page.FindAll(".bubble img"));
        Assert.Equal("<img src=x onerror=alert(1)>", page.Find(".bubble-text").TextContent);
    }

    [Fact]
    public void Sending_ClearsTheBox_AndReadsAgain()
    {
        var page = OpenMatchChat(Thread());
        Assert.True(page.Find("[data-send]").HasAttribute("disabled"));

        page.Find("#chat-text").Input("Geliyorum");
        page.Find(".chat-form").Submit();

        Assert.Equal("""{"text":"Geliyorum"}""", Api.Requests.Single(r => r.Route == $"POST {MatchThread}").Body);
        Assert.Equal(2, Api.Routes.Count(r => r == $"GET {MatchThread}"));
        Assert.Equal("", page.Find("#chat-text").GetAttribute("value") ?? "");
    }

    [Fact]
    public void ARefusedMessage_StaysInTheBox()
    {
        var page = OpenMatchChat(Thread());
        Api.On($"POST {MatchThread}", () => TestDoubles.FakeApi.Problem(HttpStatusCode.TooManyRequests, "chat.too_fast"));

        page.Find("#chat-text").Input("Geliyorum");
        page.Find(".chat-form").Submit();

        Assert.Equal("Geliyorum", page.Find("#chat-text").GetAttribute("value"));
        Assert.Contains("Çok hızlı yazıyorsun", page.Find(".form-error").TextContent);
    }

    [Fact]
    public void AClosedChat_CanOnlyBeRead()
    {
        var page = OpenMatchChat(Thread(canWrite: false));

        Assert.Empty(page.FindAll(".chat-form"));
        Assert.Contains("yalnızca okunur", page.Find("[data-closed]").TextContent);
    }

    [Fact]
    public void SomeoneOutsideTheRoster_IsTold()
    {
        Api.On($"GET {MatchThread}", () => TestDoubles.FakeApi.Problem(HttpStatusCode.Forbidden, "chat.not_on_roster"));
        Navigation.NavigateTo($"/matches/{MatchId}/chat");
        var page = Render<MatchChat>(p => p.Add(c => c.MatchId, MatchId));

        Assert.Contains("yalnızca maçın kadrosu görür", page.Markup);
        Assert.Empty(page.FindAll(".chat-form"));
    }

    [Fact]
    public void ReportingAMessage_GoesWithTheMessage_NotThePlayer()
    {
        Api.On($"POST api/messages/{MessageId}/report", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        var page = OpenMatchChat(Thread());

        page.Find("[data-more]").Click();
        page.Find("[data-choice=report]").Click();
        page.Find("[data-continue]").Click();
        Assert.Contains("Mesajın metni bildirime eklenir", page.Find("[data-with-message]").TextContent);
        page.Find("[data-reason=Harassment]").Change(true);
        page.Find("[data-send-report]").Click();

        Assert.Equal("""{"reason":"Harassment","note":null}""", Api.Requests.Single(r => r.Route == $"POST api/messages/{MessageId}/report").Body);
        Assert.Contains("bildirildi ve engellendi", page.Find(".notice").TextContent);
    }

    [Fact]
    public void ASignal_BringsTheNewMessage_WithoutWaiting()
    {
        var page = OpenMatchChat(ThreadOf(false, Row(1, "bir")));
        Now(ThreadOf(false, Row(1, "bir"), Row(2, "iki")));

        Live.Ring(new ChatSignal(ChatChange.Message, null, FriendId, null)); // başka sohbet
        Assert.Equal(1, Reads);
        Live.Ring(Signal(ChatChange.Message));

        page.WaitForAssertion(() => Assert.Equal(["bir", "iki"], page.FindAll(".bubble-text").Select(b => b.TextContent)));
        page.WaitForAssertion(() => Assert.Equal(2, Marks));
        Assert.Contains("11:02:00", Api.Requests.Last(r => r.Route == $"POST {MatchThread}/read").Body);
    }

    [Fact]
    public async Task SignalsDuringARead_CauseOneMoreRead_NotOneEach()
    {
        var page = OpenMatchChat(ThreadOf(false, Row(1, "bir")));
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        Api.OnAsync($"GET {MatchThread}", () => answer.Task);

        for (var i = 0; i < 5; i++)
        {
            Live.Ring(Signal(ChatChange.Read));
        }

        page.WaitForAssertion(() => Assert.Equal(2, Reads));
        Now(ThreadOf(false, Row(1, "bir"), Row(2, "iki")));
        await page.InvokeAsync(() => answer.SetResult(TestDoubles.FakeApi.Json(HttpStatusCode.OK, ThreadOf(false, Row(1, "bir")))));

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".bubble-text").Count));
        Assert.Equal(3, Reads);
    }

    [Fact]
    public void AfterReconnecting_TheOpenChatIsReadOnce()
    {
        var page = OpenMatchChat(ThreadOf(false, Row(1, "bir")));

        Live.Reopen();

        page.WaitForAssertion(() => Assert.Equal(2, Reads));
    }

    /// <summary>Arka plandaki sekme "görüldü" dedirtmez; sayfaya dönünce ya da sona inince dedirtir.</summary>
    [Fact]
    public async Task AMessageNobodyLooksAt_IsNotMarkedRead_UntilTheyDo()
    {
        OnScreen(false);
        var page = OpenMatchChat(ThreadOf(false, Row(1, "bir")));
        Assert.Equal(0, Marks);

        OnScreen(true);
        await page.InvokeAsync(page.FindComponent<ChatThread>().Instance.Look);
        Assert.Equal(1, Marks);

        OnScreen(false);
        Now(ThreadOf(false, Row(1, "bir"), Row(2, "iki")));
        Live.Ring(Signal(ChatChange.Message));
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".bubble-text").Count));
        Assert.Equal(1, Marks);

        OnScreen(true);
        await page.InvokeAsync(page.FindComponent<ChatThread>().Instance.Returned);
        page.WaitForAssertion(() => Assert.Equal(2, Marks));
        Assert.True(Live.Woken);
    }

    [Theory]
    [InlineData("null", "false", "sent", "Gönderildi")]
    [InlineData("0", "false", "sent", "Gönderildi")]
    [InlineData("0", "true", "delivered", "Ulaştı")]
    [InlineData("null", "true", "delivered", "Ulaştı")] // "görüldü" ayarı kapalı: en çok bu
    [InlineData("1", "true", "seen", "Görüldü")]
    public void MyMessage_HasTicks(string seenBy, string delivered, string expected, string label)
    {
        Api.On($"GET {FriendThread}", HttpStatusCode.OK, ThreadOf(false, Row(1, "onunki"), Row(2, "benimki", mine: true, seenBy: seenBy, delivered: delivered)));
        Navigation.NavigateTo($"/friends/{FriendId}/messages");

        var ticks = Assert.Single(Render<DirectChat>(p => p.Add(c => c.FriendId, FriendId)).FindAll("[data-ticks]")); // onunkinde yok

        Assert.Equal((expected, label), (ticks.GetAttribute("data-ticks"), ticks.GetAttribute("aria-label")));
        Assert.Equal(expected == "sent" ? 1 : 2, ticks.QuerySelectorAll("path").Length);
        Assert.Equal("", ticks.TextContent.Trim()); // sayı yalnızca kadroda
    }

    [Fact]
    public void OnTheRoster_BlueTicksSayHowMany()
    {
        var page = OpenMatchChat(ThreadOf(false,
            Row(1, "bir", mine: true, seenBy: "5", delivered: "true"), Row(2, "iki", mine: true, seenBy: "0", delivered: "true"), Row(3, "", mine: true, deleted: true)));

        Assert.Equal(["5", ""], page.FindAll("[data-ticks]").Select(t => t.TextContent.Trim()));
        Assert.Equal(["5 kişi gördü", "Ulaştı"], page.FindAll("[data-ticks]").Select(t => t.GetAttribute("aria-label")));
    }

    /// <summary>İki gri tik: bağlantı açılınca ve her yeni mesajda, hangi sayfada olursa olsun bildirilir; okuma ve ulaşma sinyali bildirmez.</summary>
    [Fact]
    public void TheApp_ReportsWhatItReceived()
    {
        Navigation.NavigateTo($"/matches/{MatchId}/chat");
        var layout = Render<Layout.AppLayout>();
        int Reports() => Api.Routes.Count(r => r == "POST api/me/messages/delivered");
        layout.WaitForAssertion(() => Assert.Equal(1, Reports()));

        Live.Ring(Signal(ChatChange.Message));
        layout.WaitForAssertion(() => Assert.Equal(2, Reports()));
        Live.Ring(Signal(ChatChange.Delivered));
        Live.Ring(Signal(ChatChange.Read));
        Live.Reopen();
        layout.WaitForAssertion(() => Assert.Equal(3, Reports()));
    }

    [Fact]
    public void DeletingMyMessage_AsksOnce_ThenLeavesAMark()
    {
        var page = OpenMatchChat(ThreadOf(false, Row(1, "bir"), Row(2, "yanlış", mine: true)));
        Api.On("DELETE api/messages/00000000-0000-0000-0000-000000000002", () => new HttpResponseMessage(HttpStatusCode.NoContent));

        page.Find("[data-delete]").Click();
        Assert.Contains("geri alınamaz", page.Find("[role=dialog]").TextContent);
        Assert.DoesNotContain(Api.Routes, r => r.StartsWith("DELETE", StringComparison.Ordinal));
        Now(ThreadOf(false, Row(1, "bir"), Row(2, "", mine: true, deleted: true)));
        page.Find("[data-delete-message]").Click();

        page.WaitForAssertion(() => Assert.Equal("Bu mesaj silindi", page.Find("[data-deleted]").TextContent));
        Assert.Empty(page.FindAll("[role=dialog]"));
        Assert.Empty(page.FindAll("[data-delete]")); // bir daha silinemez
        Assert.DoesNotContain("yanlış", page.Markup);
    }

    /// <summary>Son sayfa yeniden okununca gelmez; sinyaldeki Id bulur.</summary>
    [Fact]
    public void ADeletedMessage_DisappearsFromAnOlderPageToo()
    {
        var page = OpenMatchChat(ThreadOf(true, Row(5, "yeni")));
        Now(ThreadOf(false, Row(1, "eski")));
        page.Find("[data-older]").Click();
        Now(ThreadOf(true, Row(5, "yeni")));

        Live.Ring(Signal(ChatChange.Deleted, 1));

        page.WaitForAssertion(() => Assert.Single(page.FindAll("[data-deleted]")));
        Assert.Equal(["yeni"], page.FindAll(".bubble-text").Select(b => b.TextContent));
    }

    [Fact]
    public void WhatICannotSeeAnymore_LeavesTheScreen()
    {
        var page = OpenMatchChat(ThreadOf(false, Row(1, "engelleyenin"), Row(2, "kalan")));
        Now(ThreadOf(false, Row(2, "kalan")));

        Live.Ring(Signal(ChatChange.Message));

        page.WaitForAssertion(() => Assert.Equal(["kalan"], page.FindAll(".bubble-text").Select(b => b.TextContent)));
    }

    /// <summary>Telefon uyurken bir sayfadan çok mesaj gelmiş: aradaki boşluk sessizce atlanmaz, düğmeyle okunur.</summary>
    [Fact]
    public void WhenMoreThanAPageWasMissed_TheGapCanBeRead()
    {
        var page = OpenMatchChat(ThreadOf(false, Row(1, "bir")));
        Assert.Empty(page.FindAll("[data-older]"));
        Now(ThreadOf(true, Row(8, "sekiz"), Row(9, "dokuz")));

        Live.Reopen();

        page.WaitForAssertion(() => Assert.Equal(["sekiz", "dokuz"], page.FindAll(".bubble-text").Select(b => b.TextContent)));
        Assert.Single(page.FindAll("[data-older]"));
    }

    [Fact]
    public void Messages_FollowsNewOnes_AndNamesADeletedLast()
    {
        const string row = """[{"matchId":null,"friendId":"bbbbbbbb-0000-0000-0000-000000000002","title":"Mert K.","matchStartsAt":null,"lastText":"$TEXT","lastSenderName":"Mert K.","lastIsMine":false,"lastAt":"2026-12-04T10:00:00+00:00","unread":0,"jersey":null,"lastIsDeleted":$DELETED}]""";
        Api.On("GET api/me/conversations", HttpStatusCode.OK, row.Replace("$TEXT", "Selam").Replace("$DELETED", "false"));
        var page = Open<Messages>("/messages");
        Assert.Equal("Selam", page.Find(".conversation-last").TextContent);

        Api.On("GET api/me/conversations", HttpStatusCode.OK, row.Replace("$TEXT", "").Replace("$DELETED", "true"));
        Live.Ring(new ChatSignal(ChatChange.Deleted, null, FriendId, Guid.NewGuid()));

        page.WaitForAssertion(() => Assert.Equal("Bu mesaj silindi", page.Find(".conversation-last").TextContent));
    }

    [Fact]
    public void TheBell_FollowsASignal_ButLeavesTheOpenChatToItsOwnPage()
    {
        const string count = "GET api/me/notifications/unread-count";
        Navigation.NavigateTo($"/matches/{MatchId}/chat");
        var layout = Render<Layout.AppLayout>();
        layout.WaitForAssertion(() => Assert.Equal("3", layout.Find(".bell-count").TextContent));
        Assert.True(Live.Started);
        Api.On(count, HttpStatusCode.OK, """{"count":1,"friendRequests":0,"messages":7}""");
        var before = Api.Routes.Count(r => r == count);

        Live.Ring(Signal(ChatChange.Message));
        Live.Ring(new ChatSignal(ChatChange.Read, null, FriendId, null));
        Assert.Equal(before, Api.Routes.Count(r => r == count));

        Live.Ring(new ChatSignal(ChatChange.Message, null, FriendId, null));
        layout.WaitForAssertion(() => Assert.Equal("8", layout.Find(".bell-count").TextContent));
    }

    [Fact]
    public void WithAFriend_TheNameIsTheTitle_NotOnEveryBubble()
    {
        Api.On($"GET {FriendThread}", HttpStatusCode.OK, Thread().Replace("Demo Saha", "Ahmet Y.", StringComparison.Ordinal));
        Navigation.NavigateTo($"/friends/{FriendId}/messages");

        var page = Render<DirectChat>(p => p.Add(c => c.FriendId, FriendId));

        Assert.Equal("Ahmet Y.", page.Find("h1").TextContent);
        Assert.Empty(page.FindAll(".bubble-name"));
    }

    [Fact]
    public void Messages_ListsMatchesAndFriends_WithTheirUnreadCounts()
    {
        Api.On("GET api/me/conversations", HttpStatusCode.OK, $$"""
            [{"matchId":"{{MatchId}}","friendId":null,"title":"Demo Saha","matchStartsAt":"2026-12-05T18:00:00+00:00","lastText":"Tamam","lastSenderName":"Ahmet Y.","lastIsMine":false,"lastAt":"2026-12-04T11:55:00+00:00","unread":2,"jersey":null},
             {"matchId":null,"friendId":"{{FriendId}}","title":"Mert K.","matchStartsAt":null,"lastText":"Görüşürüz","lastSenderName":"Mert K.","lastIsMine":true,"lastAt":"2026-12-04T10:00:00+00:00","unread":0,"jersey":null}]
            """);

        var page = Open<Messages>("/messages");

        var rows = page.FindAll(".conversation");
        Assert.Equal([$"/matches/{MatchId}/chat", $"/friends/{FriendId}/messages"], rows.Select(r => r.GetAttribute("href")));
        Assert.Equal(["Ahmet Y.: Tamam", "Sen: Görüşürüz"], page.FindAll(".conversation-last").Select(l => l.TextContent));
        Assert.Equal("2", page.Find(".conversation .count-dot").TextContent);
        Assert.Equal("page", page.Find(".inbox-tabs a[href='/messages']").GetAttribute("aria-current"));
    }

    [Fact]
    public void TheBell_CountsMessagesToo()
    {
        Navigation.NavigateTo("/me");
        var layout = Render<Layout.AppLayout>();

        layout.WaitForAssertion(() => Assert.Equal("3", layout.Find("a[href='/notifications'] .bell-count").TextContent));
        Assert.Equal("Bildirimler, 1 okunmamış, 2 yeni mesaj", layout.Find("a[href='/notifications']").GetAttribute("aria-label"));
    }

    [Fact]
    public void WithoutMessages_ThereIsNoList()
    {
        Api.On("GET api/me/conversations", HttpStatusCode.OK, "[]");

        Assert.Contains("Henüz mesajın yok.", Open<Messages>("/messages").Markup);
    }
}
