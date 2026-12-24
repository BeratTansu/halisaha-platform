using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Chat;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Sohbet uçtan uca (Dilim 32). Ahmet'in maçında Mert ve Emre kadroda, Can değil; Ahmet ile Mert arkadaş.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ChatEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private (Guid Id, string Token) _can;
    private Guid _match;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Demir");
        _can = await _scene.RegisterAsync("Can", "Şahin");
        _match = await _scene.CreateMatchAsync(_ahmet.Token);
        await _scene.JoinAsync(_match, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(_match, _ahmet.Token, _emre.Token);
        await _scene.MakeFriendsAsync(_ahmet.Token, _mert.Token);
        _scene.Clock.Advance(TimeSpan.FromSeconds(5));
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private string MatchChat => $"/api/matches/{_match}/messages";

    private static string With(Guid friend) => $"/api/me/friends/{friend}/messages";

    [Fact]
    public async Task TheRosterTalks_InOrder_WithShortNames_AndNoIds()
    {
        await Send(MatchChat, _ahmet.Token, "Sahada 20:45'te buluşalım");
        await Send(MatchChat, _mert.Token, "  Tamam\n  ");

        using var chat = await Read(MatchChat, _mert.Token);

        Assert.Equal(
            [("Ahmet Y.", false, "Sahada 20:45'te buluşalım"), ("Mert K.", true, "Tamam")],
            chat.RootElement.GetProperty("messages").EnumerateArray()
                .Select(m => (m.GetProperty("senderName").GetString(), m.GetProperty("isMine").GetBoolean(), m.GetProperty("text").GetString())));
        Assert.True(chat.RootElement.GetProperty("canWrite").GetBoolean());
        Assert.Equal(
            ["id", "isDeleted", "isDelivered", "isMine", "jersey", "seenBy", "senderName", "sentAt", "text"],
            chat.RootElement.GetProperty("messages")[0].EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task SomeoneNotOnTheRoster_NeitherReadsNorWrites()
    {
        await Send(MatchChat, _ahmet.Token, "Selam");

        await Problem("GET", MatchChat, _can.Token, null, HttpStatusCode.Forbidden, "chat.not_on_roster");
        await Problem("POST", MatchChat, _can.Token, new { text = "Ben de" }, HttpStatusCode.Forbidden, "chat.not_on_roster");
        await Problem("POST", $"{MatchChat}/read", _can.Token, new { }, HttpStatusCode.Forbidden, "chat.not_on_roster");
        await Problem("GET", MatchChat, null, null, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await Problem("GET", $"/api/matches/{Guid.NewGuid()}/messages", _ahmet.Token, null, HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task LeavingTheMatch_ClosesTheChatForHim()
    {
        await Send(MatchChat, _ahmet.Token, "Selam");
        Assert.Equal(1, await UnreadAsync(_emre.Token));

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_match}/leave", _emre.Token)).StatusCode);

        await Problem("GET", MatchChat, _emre.Token, null, HttpStatusCode.Forbidden, "chat.not_on_roster");
        Assert.Equal(0, await UnreadAsync(_emre.Token));
        Assert.Empty(await ConversationsAsync(_emre.Token));
    }

    [Fact]
    public async Task OnlyFriends_WriteToEachOther()
    {
        await Send(With(_mert.Id), _ahmet.Token, "Yarın var mısın?");

        using var chat = await Read(With(_ahmet.Id), _mert.Token);
        Assert.Equal("Yarın var mısın?", chat.RootElement.GetProperty("messages")[0].GetProperty("text").GetString());
        Assert.Equal("Ahmet Y.", chat.RootElement.GetProperty("title").GetString());

        await Problem("POST", With(_emre.Id), _ahmet.Token, new { text = "Selam" }, HttpStatusCode.NotFound, "friend.not_found");
        await Problem("GET", With(_emre.Id), _ahmet.Token, null, HttpStatusCode.NotFound, "friend.not_found");
        await Problem("POST", With(_ahmet.Id), _ahmet.Token, new { text = "Kendime" }, HttpStatusCode.NotFound, "friend.not_found");
    }

    [Fact]
    public async Task WhenTheFriendshipEnds_TheTalkIsGoneForBoth()
    {
        await Send(With(_mert.Id), _ahmet.Token, "Selam");

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/me/friends/{_mert.Id}", _ahmet.Token)).StatusCode);

        await Problem("GET", With(_mert.Id), _ahmet.Token, null, HttpStatusCode.NotFound, "friend.not_found");
        await Problem("GET", With(_ahmet.Id), _mert.Token, null, HttpStatusCode.NotFound, "friend.not_found");
        Assert.Equal(0, await UnreadAsync(_mert.Token));
        Assert.Empty(await ConversationsAsync(_mert.Token));
    }

    [Theory]
    [InlineData("", "chat.empty")]
    [InlineData("   ", "chat.empty")]
    [InlineData(null, "chat.empty")]
    public async Task AnEmptyMessage_Is400(string? text, string code) =>
        await Problem("POST", MatchChat, _ahmet.Token, new { text }, HttpStatusCode.BadRequest, code);

    [Fact]
    public async Task ALongMessage_Is400_AndFiveHundredFits()
    {
        await Problem("POST", MatchChat, _ahmet.Token, new { text = new string('a', ChatPolicy.MaxLength + 1) }, HttpStatusCode.BadRequest, "chat.too_long");
        await Send(MatchChat, _ahmet.Token, new string('a', ChatPolicy.MaxLength));
    }

    [Fact]
    public async Task TheSpeedLimit_CountsBothKindsTogether_AndPasses()
    {
        for (var i = 0; i < ChatPolicy.MaxPerMinute; i++)
        {
            await Send(i % 2 == 0 ? MatchChat : With(_mert.Id), _ahmet.Token, $"{i}");
        }

        await Problem("POST", MatchChat, _ahmet.Token, new { text = "fazla" }, HttpStatusCode.TooManyRequests, "chat.too_fast");
        await Problem("POST", With(_mert.Id), _ahmet.Token, new { text = "fazla" }, HttpStatusCode.TooManyRequests, "chat.too_fast");
        await Send(MatchChat, _mert.Token, "başkasını etkilemez");

        _scene.Clock.Advance(TimeSpan.FromSeconds(61));
        await Send(MatchChat, _ahmet.Token, "yine yazabilir");
    }

    /// <summary>Kilit olmasa üçü de "19 mesaj var" görür ve 22 mesaj olurdu.</summary>
    [Fact]
    public async Task TheSpeedLimit_HoldsWhenRequestsArriveTogether()
    {
        for (var i = 0; i < ChatPolicy.MaxPerMinute - 1; i++)
        {
            await Send(MatchChat, _ahmet.Token, $"{i}");
        }

        var answers = await _scene.WhileProfileIsLockedAsync(_ahmet.Id, _ => Task.CompletedTask,
            () => [.. Enumerable.Range(0, 3).Select(_ => _scene.SendAsync("POST", MatchChat, _ahmet.Token, new { text = "aynı anda" }))]);

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], answers.Select(a => a.StatusCode).Order());
        Assert.Equal(ChatPolicy.MaxPerMinute, await _scene.QueryAsync(c => c.ChatMessages.CountAsync(m => m.SenderId == _ahmet.Id)));
    }

    [Fact]
    public async Task Unread_CountsOthersMessages_UntilRead_AndNewOnesAgain()
    {
        await Send(MatchChat, _ahmet.Token, "bir");
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        await Send(With(_mert.Id), _ahmet.Token, "iki");
        Assert.Equal((2, 0), (await UnreadAsync(_mert.Token), await UnreadAsync(_ahmet.Token))); // kendi yazdığım okunmamış sayılmaz

        Assert.Equal(
            [(_ahmet.Id, "iki", 1), (_match, "bir", 1)],
            (await ConversationsAsync(_mert.Token)).Select(c => (c.Id, c.LastText, c.Unread)));

        using var chat = await Read(MatchChat, _mert.Token);
        var seen = chat.RootElement.GetProperty("messages")[0].GetProperty("sentAt").GetDateTimeOffset();
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        await Send(MatchChat, _ahmet.Token, "okurken gelen");
        await NoContent($"{MatchChat}/read", _mert.Token, new { upTo = seen });
        await NoContent($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        Assert.Equal(1, await UnreadAsync(_mert.Token)); // görmediği okunmuş sayılmadı

        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        await NoContent($"{MatchChat}/read", _mert.Token, new { upTo = seen }); // geri gitmez
        Assert.Equal(0, await UnreadAsync(_mert.Token));
    }

    [Fact]
    public async Task ANewcomer_ReadsTheHistory_ButItIsNotUnread()
    {
        await Send(MatchChat, _ahmet.Token, "önceden");
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        await _scene.JoinAsync(_match, _ahmet.Token, _can.Token);

        Assert.Equal(0, await UnreadAsync(_can.Token));
        using var chat = await Read(MatchChat, _can.Token);
        Assert.Single(chat.RootElement.GetProperty("messages").EnumerateArray());
    }

    [Fact]
    public async Task ABlock_HidesTheMessages_InBothDirections()
    {
        await Send(MatchChat, _mert.Token, "Mert'ten");
        await Send(MatchChat, _ahmet.Token, "Ahmet'ten");
        using var before = await Read(MatchChat, _ahmet.Token);
        var fromMert = before.RootElement.GetProperty("messages")[0].GetProperty("id").GetGuid();

        await NoContent($"/api/messages/{fromMert}/block", _ahmet.Token, null);

        Assert.Equal(["Ahmet'ten"], await TextsAsync(MatchChat, _ahmet.Token));
        Assert.Equal(["Mert'ten"], await TextsAsync(MatchChat, _mert.Token));
        Assert.Equal(["Mert'ten", "Ahmet'ten"], await TextsAsync(MatchChat, _emre.Token));
        Assert.Equal(0, await UnreadAsync(_ahmet.Token));
        await Problem("GET", With(_ahmet.Id), _mert.Token, null, HttpStatusCode.NotFound, "friend.not_found");
    }

    [Fact]
    public async Task ReportingAMessage_KeepsItsText_ForTheAdminOnly_AndBlocks()
    {
        await Send(MatchChat, _emre.Token, "Kötü söz");
        await Send(MatchChat, _emre.Token, "Başka mesaj");
        using var chat = await Read(MatchChat, _ahmet.Token);
        var id = chat.RootElement.GetProperty("messages").EnumerateArray().Single(m => m.GetProperty("text").GetString() == "Kötü söz").GetProperty("id").GetGuid();

        await Problem("POST", $"/api/messages/{id}/report", _emre.Token, new { reason = "Harassment" }, HttpStatusCode.NotFound, "chat.message_not_found");
        await Problem("POST", $"/api/messages/{id}/report", _can.Token, new { reason = "Harassment" }, HttpStatusCode.NotFound, "chat.message_not_found");
        await NoContent($"/api/messages/{id}/report", _ahmet.Token, new { reason = "Harassment", note = "Maçtan sonra" });

        var report = await _scene.QueryAsync(c => c.Reports.SingleAsync(r => r.ReportedId == _emre.Id));
        Assert.Equal(("Kötü söz", "Maçtan sonra", _ahmet.Id), (report.MessageText, report.Note, report.ReporterId));
        Assert.Empty(await TextsAsync(MatchChat, _ahmet.Token));

        // Yönetici bildirilen metni görür; sohbetin kendisini ve öbür mesajı göremez.
        var admin = await AdminTokenAsync();
        using var reports = await Read("/api/admin/reports", admin);
        Assert.Contains("Kötü söz", reports.RootElement.GetRawText());
        Assert.DoesNotContain("Başka mesaj", reports.RootElement.GetRawText());
        await Problem("GET", MatchChat, admin, null, HttpStatusCode.Forbidden, "chat.not_on_roster");
    }

    [Fact]
    public async Task DeletingMyMessage_RemovesTheTextForEveryone_AndLeavesAMark()
    {
        await Send(MatchChat, _ahmet.Token, "numaram 0532");
        await Send(MatchChat, _mert.Token, "tamam");
        var id = await IdOfAsync(MatchChat, _ahmet.Token, "numaram 0532");

        await Delete(id, _ahmet.Token);
        var deletedAt = await _scene.QueryAsync(c => c.ChatMessages.Where(m => m.Id == id).Select(m => m.DeletedAt).SingleAsync());
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        await Delete(id, _ahmet.Token); // ikinci dokunuş hata değil, an da değişmez

        foreach (var token in new[] { _ahmet.Token, _mert.Token })
        {
            using var chat = await Read(MatchChat, token);
            Assert.Equal(
                [("", true), ("tamam", false)],
                chat.RootElement.GetProperty("messages").EnumerateArray()
                    .Select(m => (m.GetProperty("text").GetString(), m.GetProperty("isDeleted").GetBoolean())));
        }

        var row = await _scene.QueryAsync(c => c.ChatMessages.SingleAsync(m => m.Id == id));
        Assert.Equal(("", deletedAt), (row.Text, row.DeletedAt));
    }

    [Fact]
    public async Task OnlyMyOwnMessage_CanBeDeleted()
    {
        await Send(MatchChat, _ahmet.Token, "kadroya");
        await Send(With(_mert.Id), _ahmet.Token, "Mert'e");
        var toRoster = await IdOfAsync(MatchChat, _ahmet.Token, "kadroya");
        var toMert = await IdOfAsync(With(_mert.Id), _ahmet.Token, "Mert'e");

        await Problem("DELETE", $"/api/messages/{toRoster}", _mert.Token, null, HttpStatusCode.NotFound, "chat.message_not_found");
        await Problem("DELETE", $"/api/messages/{toRoster}", _can.Token, null, HttpStatusCode.NotFound, "chat.message_not_found");
        await Problem("DELETE", $"/api/messages/{toMert}", _mert.Token, null, HttpStatusCode.NotFound, "chat.message_not_found");
        await Problem("DELETE", $"/api/messages/{toRoster}", null, null, HttpStatusCode.Unauthorized, "auth.unauthenticated");
        Assert.Equal(["kadroya"], await TextsAsync(MatchChat, _mert.Token));
        Assert.Equal(["Mert'e"], await TextsAsync(With(_ahmet.Id), _mert.Token));

        await Delete(toMert, _ahmet.Token);
        Assert.Equal([""], await TextsAsync(With(_ahmet.Id), _mert.Token));
    }

    [Fact]
    public async Task AMessage_CanBeDeleted_AfterTheChatIsClosed_ButNotAfterLeaving()
    {
        await Send(MatchChat, _ahmet.Token, "eski");
        await Send(MatchChat, _emre.Token, "ayrılanın");
        var mine = await IdOfAsync(MatchChat, _ahmet.Token, "eski");
        var emres = await IdOfAsync(MatchChat, _emre.Token, "ayrılanın");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_match}/leave", _emre.Token)).StatusCode);

        await Problem("DELETE", $"/api/messages/{emres}", _emre.Token, null, HttpStatusCode.NotFound, "chat.message_not_found");

        _scene.Clock.Advance(ChatPolicy.MatchWriteWindow + TimeSpan.FromHours(2));
        await Problem("POST", MatchChat, _ahmet.Token, new { text = "geç" }, HttpStatusCode.Conflict, "chat.closed");
        await Delete(mine, _ahmet.Token);
        Assert.Equal(["", "ayrılanın"], await TextsAsync(MatchChat, _ahmet.Token));
    }

    [Fact]
    public async Task ADeletedMessage_IsNotUnread_AndTheListSaysSo()
    {
        await Send(MatchChat, _ahmet.Token, "kadroya");
        await Send(With(_mert.Id), _ahmet.Token, "Mert'e");
        Assert.Equal(2, await UnreadAsync(_mert.Token));

        await Delete(await IdOfAsync(MatchChat, _ahmet.Token, "kadroya"), _ahmet.Token);
        await Delete(await IdOfAsync(With(_mert.Id), _ahmet.Token, "Mert'e"), _ahmet.Token);

        Assert.Equal(0, await UnreadAsync(_mert.Token));
        using var json = await Read("/api/me/conversations", _mert.Token);
        Assert.Equal(
            [("", true, 0), ("", true, 0)],
            json.RootElement.EnumerateArray().Select(c => (
                c.GetProperty("lastText").GetString(), c.GetProperty("lastIsDeleted").GetBoolean(), c.GetProperty("unread").GetInt32())));
    }

    /// <summary>Satır da silinseydi "yaz, sil, yaz" sınırı aşardı.</summary>
    [Fact]
    public async Task Deleting_DoesNotResetTheSpeedLimit()
    {
        for (var i = 0; i < ChatPolicy.MaxPerMinute; i++)
        {
            await Send(MatchChat, _ahmet.Token, $"{i}");
        }

        await Delete(await IdOfAsync(MatchChat, _ahmet.Token, "0"), _ahmet.Token);

        await Problem("POST", MatchChat, _ahmet.Token, new { text = "fazla" }, HttpStatusCode.TooManyRequests, "chat.too_fast");
    }

    [Fact]
    public async Task DeletingAReportedMessage_KeepsTheAdminsCopy()
    {
        await Send(MatchChat, _emre.Token, "Kötü söz");
        var id = await IdOfAsync(MatchChat, _emre.Token, "Kötü söz");
        await NoContent($"/api/messages/{id}/report", _ahmet.Token, new { reason = "Harassment" });

        await Delete(id, _emre.Token);

        Assert.Equal("Kötü söz", await _scene.QueryAsync(c => c.Reports.Where(r => r.ReportedId == _emre.Id).Select(r => r.MessageText).SingleAsync()));
    }

    [Fact]
    public async Task ADeletedMessage_CannotBeReported_ButItsSenderCanBeBlocked()
    {
        await Send(MatchChat, _emre.Token, "Kötü söz");
        var id = await IdOfAsync(MatchChat, _emre.Token, "Kötü söz");
        await Delete(id, _emre.Token);

        await Problem("POST", $"/api/messages/{id}/report", _ahmet.Token, new { reason = "Harassment" }, HttpStatusCode.NotFound, "chat.message_not_found");
        await NoContent($"/api/messages/{id}/block", _ahmet.Token, null);

        Assert.Empty(await TextsAsync(MatchChat, _ahmet.Token));
    }

    [Fact]
    public async Task TheSender_SeesHowManyRead_AndNobodyElseDoes()
    {
        await Send(MatchChat, _ahmet.Token, "bir");
        Assert.Equal([0], await SeenAsync(MatchChat, _ahmet.Token));

        await NoContent($"{MatchChat}/read", _ahmet.Token, new { }); // kendim sayılmam
        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        await NoContent($"{MatchChat}/read", _emre.Token, new { });
        await Send(MatchChat, _ahmet.Token, "iki");
        await NoContent($"{MatchChat}/read", _emre.Token, new { });

        Assert.Equal([2, 1], await SeenAsync(MatchChat, _ahmet.Token));
        Assert.Equal([null, null], await SeenAsync(MatchChat, _mert.Token));
    }

    [Fact]
    public async Task AFriend_ReadsMyMessage_AndISeeIt()
    {
        await Send(With(_mert.Id), _ahmet.Token, "Selam");
        Assert.Equal([0], await SeenAsync(With(_mert.Id), _ahmet.Token));

        await NoContent($"{With(_ahmet.Id)}/read", _mert.Token, new { });

        Assert.Equal([1], await SeenAsync(With(_mert.Id), _ahmet.Token));
        Assert.Equal([null], await SeenAsync(With(_ahmet.Id), _mert.Token));
    }

    [Fact]
    public async Task WithReceiptsOff_NeitherSideSees()
    {
        await SetReceiptsAsync(_mert.Token, "Mert", "Kaya", false);
        await Send(With(_mert.Id), _ahmet.Token, "Ahmet'ten");
        await Send(With(_ahmet.Id), _mert.Token, "Mert'ten");
        await Send(MatchChat, _ahmet.Token, "kadroya");
        await NoContent($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await NoContent($"{With(_mert.Id)}/read", _ahmet.Token, new { });
        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        await NoContent($"{MatchChat}/read", _emre.Token, new { });

        Assert.Equal([0, null], await SeenAsync(With(_mert.Id), _ahmet.Token)); // Mert gördüğünü söylemez
        Assert.Equal([null, null], await SeenAsync(With(_ahmet.Id), _mert.Token)); // Ahmet'inkini de görmez
        Assert.Equal([1], await SeenAsync(MatchChat, _ahmet.Token)); // yalnızca Emre
        Assert.Equal(0, await UnreadAsync(_mert.Token)); // kendi rozeti yine çalışır
    }

    /// <summary>Kapalıyken okuduğu, ayarı açınca Ahmet'e belli olmamalı; Mert'in o sırada yazdıkları da öyle.</summary>
    [Fact]
    public async Task TurningReceiptsOnAgain_TellsNothingAboutTheTimeTheyWereOff()
    {
        await SetReceiptsAsync(_mert.Token, "Mert", "Kaya", false);
        await Send(With(_mert.Id), _ahmet.Token, "kapalıyken");
        await Send(MatchChat, _ahmet.Token, "kadroya, kapalıyken");
        await NoContent($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        await SetReceiptsAsync(_mert.Token, "Mert", "Kaya", true);
        await Send(With(_mert.Id), _ahmet.Token, "açıkken");
        await Send(MatchChat, _ahmet.Token, "kadroya, açıkken");
        await NoContent($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await NoContent($"{MatchChat}/read", _mert.Token, new { });

        Assert.Equal([0, 1], await SeenAsync(With(_mert.Id), _ahmet.Token));
        Assert.Equal([0, 1], await SeenAsync(MatchChat, _ahmet.Token));
    }

    [Fact]
    public async Task SomeoneBlockedOrGone_IsNotCounted_AndADeletedMessageHasNoCount()
    {
        await Send(MatchChat, _ahmet.Token, "bir");
        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        await NoContent($"{MatchChat}/read", _emre.Token, new { });
        Assert.Equal([2], await SeenAsync(MatchChat, _ahmet.Token));

        await NoContent($"/api/messages/{await IdOfAsync(MatchChat, _mert.Token, "bir")}/block", _mert.Token, null);
        Assert.Equal([1], await SeenAsync(MatchChat, _ahmet.Token));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_match}/leave", _emre.Token)).StatusCode);
        Assert.Equal([0], await SeenAsync(MatchChat, _ahmet.Token));

        await Delete(await IdOfAsync(MatchChat, _ahmet.Token, "bir"), _ahmet.Token);
        Assert.Equal([null], await SeenAsync(MatchChat, _ahmet.Token));
    }

    [Fact]
    public async Task TheSetting_IsInMyProfile_AndStaysWhenNotSent()
    {
        Assert.True(await ReceiptsAsync());
        await SetReceiptsAsync(_mert.Token, "Mert", "Kaya", false);
        Assert.False(await ReceiptsAsync());
        await SetReceiptsAsync(_mert.Token, "Mert", "Kaya", null);
        Assert.False(await ReceiptsAsync());

        async Task<bool> ReceiptsAsync()
        {
            using var me = await Read("/api/me", _mert.Token);
            return me.RootElement.GetProperty("profile").GetProperty("readReceipts").GetBoolean();
        }
    }

    /// <summary>Tek tik → iki gri tik: Mert okumadı, uygulaması aldı. Yalnızca yazan bilir.</summary>
    [Fact]
    public async Task AMessage_IsDelivered_OnceTheOtherAppHasReceivedIt()
    {
        await Send(With(_mert.Id), _ahmet.Token, "bir");
        await Send(MatchChat, _ahmet.Token, "iki");
        await NoContent(Delivered, _ahmet.Token, null); // benim cihazım sayılmaz
        await NoContent(Delivered, _can.Token, null); // kadroda değil
        Assert.Equal([false], await DeliveredAsync(With(_mert.Id), _ahmet.Token));
        Assert.Equal([false], await DeliveredAsync(MatchChat, _ahmet.Token));

        await NoContent(Delivered, _mert.Token, null);
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        await Send(With(_mert.Id), _ahmet.Token, "üç");

        Assert.Equal([true, false], await DeliveredAsync(With(_mert.Id), _ahmet.Token));
        Assert.Equal([true], await DeliveredAsync(MatchChat, _ahmet.Token));
        Assert.Equal([0], await SeenAsync(MatchChat, _ahmet.Token));
        Assert.Equal([null, null], await DeliveredAsync(With(_ahmet.Id), _mert.Token));
    }

    /// <summary>"Görüldü" kapalıyken en çok iki gri tik: ulaştığı bilinir, okunduğu bilinmez.</summary>
    [Fact]
    public async Task WithReceiptsOff_DeliveryIsStillShown()
    {
        await SetReceiptsAsync(_mert.Token, "Mert", "Kaya", false);
        await Send(With(_mert.Id), _ahmet.Token, "Ahmet'ten");
        await Send(With(_ahmet.Id), _mert.Token, "Mert'ten");
        foreach (var token in new[] { _ahmet.Token, _mert.Token })
        {
            await NoContent(Delivered, token, null);
        }

        await NoContent($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await NoContent($"{With(_mert.Id)}/read", _ahmet.Token, new { });

        Assert.Equal([true, null], await DeliveredAsync(With(_mert.Id), _ahmet.Token));
        Assert.Equal([0, null], await SeenAsync(With(_mert.Id), _ahmet.Token));
        Assert.Equal([null, true], await DeliveredAsync(With(_ahmet.Id), _mert.Token));
        Assert.Equal([null, null], await SeenAsync(With(_ahmet.Id), _mert.Token));
    }

    [Fact]
    public async Task DeliveryToSomeoneBlockedOrGone_DoesNotCount_AndADeletedMessageHasNoTick()
    {
        await Send(MatchChat, _ahmet.Token, "bir");
        await NoContent(Delivered, _mert.Token, null);
        await NoContent(Delivered, _emre.Token, null);
        await NoContent($"/api/messages/{await IdOfAsync(MatchChat, _mert.Token, "bir")}/block", _mert.Token, null);
        Assert.Equal([true], await DeliveredAsync(MatchChat, _ahmet.Token)); // Emre

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_match}/leave", _emre.Token)).StatusCode);
        Assert.Equal([false], await DeliveredAsync(MatchChat, _ahmet.Token));

        await Delete(await IdOfAsync(MatchChat, _ahmet.Token, "bir"), _ahmet.Token);
        Assert.Equal([null], await DeliveredAsync(MatchChat, _ahmet.Token));
    }

    private const string Delivered = "/api/me/messages/delivered";

    private async Task<List<bool?>> DeliveredAsync(string url, string token)
    {
        using var chat = await Read(url, token);
        return [.. chat.RootElement.GetProperty("messages").EnumerateArray()
            .Select(m => m.GetProperty("isDelivered") is { ValueKind: not JsonValueKind.Null } d ? d.GetBoolean() : (bool?)null)];
    }

    private async Task SetReceiptsAsync(string token, string firstName, string lastName, bool? on)
    {
        var response = await _scene.SendAsync("PUT", "/api/me/profile", token, new
        {
            firstName, lastName, preferredPosition = "Forward", side = "Any", preferredDistrictId = fixture.SeededDistrictId, readReceipts = on,
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<List<int?>> SeenAsync(string url, string token)
    {
        using var chat = await Read(url, token);
        return [.. chat.RootElement.GetProperty("messages").EnumerateArray()
            .Select(m => m.GetProperty("seenBy") is { ValueKind: JsonValueKind.Number } n ? n.GetInt32() : (int?)null)];
    }

    private async Task Delete(Guid messageId, string token) =>
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/messages/{messageId}", token)).StatusCode);

    private async Task<Guid> IdOfAsync(string url, string token, string text)
    {
        using var chat = await Read(url, token);
        return chat.RootElement.GetProperty("messages").EnumerateArray().Single(m => m.GetProperty("text").GetString() == text).GetProperty("id").GetGuid();
    }

    private async Task<string> AdminTokenAsync()
    {
        var (email, userId, _) = await SessionCookies.RegisterAsync(_scene.Client, fixture.SeededDistrictId);
        await fixture.MakeAdminAsync(userId);
        using var login = await MatchScenario.ReadJsonAsync(await SessionCookies.LoginAsync(_scene.Client, email));
        return login.RootElement.GetProperty("accessToken").GetString()!;
    }

    [Fact]
    public async Task ASuspendedPlayer_CannotWrite_AndHisFriendsDoNotSeeTheTalk()
    {
        await Send(With(_ahmet.Id), _mert.Token, "Selam");
        await _scene.QueryAsync(c => c.PlayerProfiles.Where(p => p.UserId == _mert.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, _scene.Clock.GetUtcNow())));

        await Problem("POST", MatchChat, _mert.Token, new { text = "Selam" }, HttpStatusCode.Forbidden, "profile.required");
        await Problem("POST", With(_ahmet.Id), _mert.Token, new { text = "Selam" }, HttpStatusCode.Forbidden, "profile.required");
        await Problem("GET", With(_mert.Id), _ahmet.Token, null, HttpStatusCode.NotFound, "friend.not_found");
        Assert.Equal(0, await UnreadAsync(_ahmet.Token));
    }

    [Fact]
    public async Task DeletingTheAccount_DeletesHisMessages_AndTheOnesHeGot()
    {
        await Send(MatchChat, _mert.Token, "kadroya");
        await Send(With(_ahmet.Id), _mert.Token, "gönderdiği");
        await Send(With(_mert.Id), _ahmet.Token, "aldığı");
        await Send(MatchChat, _ahmet.Token, "kalan");
        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        await NoContent(Delivered, _mert.Token, null);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/deletion", _mert.Token, new { password = SessionCookies.Password })).StatusCode);

        Assert.Equal(["kalan"], await _scene.QueryAsync(c => c.ChatMessages
            .Where(m => m.MatchId == _match || m.SenderId == _mert.Id || m.RecipientId == _mert.Id).Select(m => m.Text).ToListAsync()));
        Assert.Equal(0, await _scene.QueryAsync(c => c.MatchChatReads.CountAsync(r => r.UserId == _mert.Id)));
        Assert.Equal(0, await _scene.QueryAsync(c => c.ChatDeliveries.CountAsync(d => d.UserId == _mert.Id)));
    }

    [Fact]
    public async Task AfterTheMatch_TheChatCloses_ThenIsDeleted()
    {
        await Send(MatchChat, _ahmet.Token, "maç");
        await Send(With(_mert.Id), _ahmet.Token, "birebir");
        await NoContent($"{MatchChat}/read", _mert.Token, new { });
        var startsAt = await _scene.QueryAsync(c => c.Matches.Where(m => m.Id == _match).Select(m => m.StartsAt).SingleAsync());

        _scene.Clock.Advance(startsAt + ChatPolicy.MatchWriteWindow - _scene.Clock.GetUtcNow() + TimeSpan.FromSeconds(1));
        await using (var scope = _scene.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<HalisahaDbContext>();
            var store = scope.ServiceProvider.GetRequiredService<IChatStore>();

            // Temizlik paylaşılan veritabanında: yalnızca bu testin satırlarına bakılır, saatler gerçekçi eşikler.
            await store.DeleteExpiredAsync(startsAt, DateTimeOffset.MinValue.ToUniversalTime(), default);
            Assert.Equal(2, await context.ChatMessages.CountAsync(m => m.SenderId == _ahmet.Id));
            await store.DeleteExpiredAsync(startsAt.AddTicks(10), DateTimeOffset.MinValue.ToUniversalTime(), default);
            Assert.Equal(["birebir"], await context.ChatMessages.Where(m => m.SenderId == _ahmet.Id).Select(m => m.Text).ToListAsync());
            Assert.Equal(0, await context.MatchChatReads.CountAsync(r => r.MatchId == _match));
        }
    }

    [Fact]
    public async Task OlderMessages_ComeFiftyAtATime()
    {
        for (var i = 0; i < 53; i++)
        {
            _scene.Clock.Advance(TimeSpan.FromSeconds(4)); // dakikada 20 sınırının altında
            await Send(With(_mert.Id), _ahmet.Token, $"{i}");
        }

        var token = _ahmet.Token;
        using var last = await Read(With(_mert.Id), token);
        var messages = last.RootElement.GetProperty("messages");
        Assert.Equal((50, "3", "52", true), (
            messages.GetArrayLength(), messages[0].GetProperty("text").GetString(), messages[49].GetProperty("text").GetString(),
            last.RootElement.GetProperty("hasOlder").GetBoolean()));

        using var older = await Read($"{With(_mert.Id)}?before={Uri.EscapeDataString(messages[0].GetProperty("sentAt").GetString()!)}", token);
        Assert.Equal((3, false), (older.RootElement.GetProperty("messages").GetArrayLength(), older.RootElement.GetProperty("hasOlder").GetBoolean()));
    }

    [Fact]
    public void TheText_IsNotInToString()
    {
        Assert.DoesNotContain("gizli", new SendDirectMessageCommand(_ahmet.Id, _mert.Id, "gizli").ToString());
        Assert.DoesNotContain("gizli", new SendMatchMessageCommand(_ahmet.Id, _match, "gizli").ToString());
        Assert.DoesNotContain("gizli", new Contracts.Chat.SendMessageRequest("gizli").ToString());
    }

    private async Task Send(string url, string token, string text)
    {
        _scene.Clock.Advance(TimeSpan.FromMilliseconds(1)); // aynı anda yazılmış iki mesajın sırası belli olmaz
        var response = await _scene.SendAsync("POST", url, token, new { text });
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task NoContent(string url, string token, object? body)
    {
        var response = await _scene.SendAsync("POST", url, token, body);
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }

    private async Task Problem(string method, string url, string? token, object? body, HttpStatusCode status, string code) =>
        (await MatchScenario.AssertProblemAsync(await _scene.SendAsync(method, url, token, body), status, code)).Dispose();

    private async Task<JsonDocument> Read(string url, string token) =>
        await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", url, token));

    private async Task<List<string?>> TextsAsync(string url, string token)
    {
        using var chat = await Read(url, token);
        return [.. chat.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString())];
    }

    private async Task<int> UnreadAsync(string token)
    {
        using var json = await Read("/api/me/notifications/unread-count", token);
        return json.RootElement.GetProperty("messages").GetInt32();
    }

    private async Task<List<(Guid Id, string? LastText, int Unread)>> ConversationsAsync(string token)
    {
        using var json = await Read("/api/me/conversations", token);
        return [.. json.RootElement.EnumerateArray().Select(c => (
            (c.GetProperty("matchId").ValueKind == JsonValueKind.Null ? c.GetProperty("friendId") : c.GetProperty("matchId")).GetGuid(),
            c.GetProperty("lastText").GetString(), c.GetProperty("unread").GetInt32()))];
    }
}
