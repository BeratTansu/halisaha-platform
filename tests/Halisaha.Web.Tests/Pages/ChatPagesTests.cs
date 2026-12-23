using System.Net;
using Bunit;
using Halisaha.Web.Components;
using Halisaha.Web.Pages;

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
        Api.On("GET api/me/notifications/unread-count", HttpStatusCode.OK, """{"count":1,"friendRequests":0,"messages":2}""");
        Api.On($"POST {MatchThread}", HttpStatusCode.Created, """{"id":"dddddddd-0000-0000-0000-000000000004"}""");
        Api.On($"POST {MatchThread}/read", () => new HttpResponseMessage(HttpStatusCode.NoContent));
        Api.On($"POST {FriendThread}/read", () => new HttpResponseMessage(HttpStatusCode.NoContent));
    }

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
