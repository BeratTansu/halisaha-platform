using System.Net;
using System.Text.Json;
using Halisaha.Api.Live;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Canlı bağlantı uçtan uca (Dilim 33). Ahmet'in maçında Mert ve Emre kadroda, Can değil; Ahmet ile Mert arkadaş. "Sinyal gelmedi", hemen
/// ardından herkese giden bir sinyalle kanıtlanır (sinyaller sırayla gelir), beklemeyle değil.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LiveConnectionTests(ApiFixture fixture) : IAsyncLifetime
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
        await _scene.MakeFriendsAsync(_ahmet.Token, _can.Token);
        await _scene.MakeFriendsAsync(_mert.Token, _can.Token);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private string MatchChat => $"/api/matches/{_match}/messages";

    private static string With(Guid friend) => $"/api/me/friends/{friend}/messages";

    [Fact]
    public async Task AMessageToTheRoster_RingsForTheRoster_WithoutItsText()
    {
        await using var ahmet = await OpenAsync(_ahmet.Token);
        await using var mert = await OpenAsync(_mert.Token);
        await using var mertsPhone = await OpenAsync(_mert.Token);
        await using var can = await OpenAsync(_can.Token);

        await Post(MatchChat, _ahmet.Token, new { text = "gizli söz" });

        foreach (var socket in new[] { ahmet, mert, mertsPhone }) // yazanın öbür cihazı da
        {
            Assert.Equal($$"""{"change":"Message","matchId":"{{_match}}","friendId":null,"messageId":null}""", (await socket.NextAsync()).GetRawText());
        }

        await Post(With(_can.Id), _ahmet.Token, new { text = "sana" });
        Assert.Equal(_ahmet.Id, Friend(await can.NextAsync())); // ilk gelen bu: kadronunki Can'a gitmedi
    }

    [Fact]
    public async Task ADirectMessage_RingsForBoth_EachWithTheOtherSide()
    {
        await using var ahmet = await OpenAsync(_ahmet.Token);
        await using var mert = await OpenAsync(_mert.Token);
        await using var emre = await OpenAsync(_emre.Token);

        await Post(With(_mert.Id), _ahmet.Token, new { text = "Selam" });
        await Post(MatchChat, _ahmet.Token, new { text = "kadroya" });

        Assert.Equal(_ahmet.Id, Friend(await mert.NextAsync()));
        Assert.Equal(_mert.Id, Friend(await ahmet.NextAsync()));
        Assert.Equal(_match, (await emre.NextAsync()).GetProperty("matchId").GetGuid());
    }

    /// <summary>Bağlantıları açık kalsa da çıkan, engellenen ve askıya alınan kişiye sinyal gitmez: alıcılar her seferinde yeniden sorulur.</summary>
    [Fact]
    public async Task SomeoneWhoLeft_WasBlocked_OrSuspended_HearsNothing_ThoughStillConnected()
    {
        var kerem = await _scene.RegisterAsync("Kerem", "Usta");
        await _scene.JoinAsync(_match, _ahmet.Token, kerem.Token);
        await _scene.MakeFriendsAsync(_can.Token, _emre.Token);
        await _scene.MakeFriendsAsync(_can.Token, kerem.Token);
        await using var left = await OpenAsync(_emre.Token);
        await using var blocked = await OpenAsync(_mert.Token);
        await using var suspended = await OpenAsync(kerem.Token);
        await using var ahmet = await OpenAsync(_ahmet.Token);

        await Post($"/api/matches/{_match}/leave", _emre.Token, null);
        await Post("/api/me/blocks", _ahmet.Token, new { userId = _mert.Id });
        await SuspendAsync(_scene.Clock.GetUtcNow());
        await Post(MatchChat, _ahmet.Token, new { text = "kalanlara" });
        Assert.Equal("Message", Change(await ahmet.NextAsync()));

        await Post(With(_emre.Id), _can.Token, new { text = "sana" });
        await Post(With(_mert.Id), _can.Token, new { text = "sana" });
        Assert.Equal(_can.Id, Friend(await left.NextAsync()));
        Assert.Equal(_can.Id, Friend(await blocked.NextAsync()));

        await SuspendAsync(null); // askı kalkınca yine gelir; ilk gelen bu, aradaki kadro mesajı gitmemiş
        await Post(With(kerem.UserId), _can.Token, new { text = "sana" });
        Assert.Equal(_can.Id, Friend(await suspended.NextAsync()));

        Task<int> SuspendAsync(DateTimeOffset? at) => _scene.QueryAsync(c => c.PlayerProfiles.Where(p => p.UserId == kerem.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, at)));
    }

    [Fact]
    public async Task ADeletion_NamesTheMessage()
    {
        await Post(MatchChat, _ahmet.Token, new { text = "yanlış" });
        await Post(With(_mert.Id), _ahmet.Token, new { text = "yanlış" });
        var ids = await _scene.QueryAsync(c => c.ChatMessages.Where(m => m.SenderId == _ahmet.Id)
            .OrderBy(m => m.RecipientId == null ? 0 : 1).Select(m => m.Id).ToListAsync());
        await using var mert = await OpenAsync(_mert.Token);

        foreach (var id in ids)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/messages/{id}", _ahmet.Token)).StatusCode);
        }

        Assert.Equal($$"""{"change":"Deleted","matchId":"{{_match}}","friendId":null,"messageId":"{{ids[0]}}"}""", (await mert.NextAsync()).GetRawText());
        Assert.Equal($$"""{"change":"Deleted","matchId":null,"friendId":"{{_ahmet.Id}}","messageId":"{{ids[1]}}"}""", (await mert.NextAsync()).GetRawText());
    }

    [Fact]
    public async Task Reading_RingsOnlyForTheAuthor_AndOnlyOnce()
    {
        await Post(MatchChat, _ahmet.Token, new { text = "bir" });
        await Post(With(_mert.Id), _ahmet.Token, new { text = "iki" });
        await using var ahmet = await OpenAsync(_ahmet.Token);
        await using var emre = await OpenAsync(_emre.Token);

        await Post($"{MatchChat}/read", _mert.Token, new { });
        await Post($"{MatchChat}/read", _mert.Token, new { }); // yeni görülen yok
        await Post($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await Post($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await Post(MatchChat, _mert.Token, new { text = "üç" });

        Assert.Equal($$"""{"change":"Read","matchId":"{{_match}}","friendId":null,"messageId":null}""", (await ahmet.NextAsync()).GetRawText());
        Assert.Equal($$"""{"change":"Read","matchId":null,"friendId":"{{_mert.Id}}","messageId":null}""", (await ahmet.NextAsync()).GetRawText());
        Assert.Equal("Message", Change(await ahmet.NextAsync()));
        Assert.Equal("Message", Change(await emre.NextAsync()));
    }

    [Fact]
    public async Task Delivery_RingsForEachAuthor_OncePerChat()
    {
        await Post(MatchChat, _ahmet.Token, new { text = "bir" });
        await Post(MatchChat, _ahmet.Token, new { text = "iki" });
        await Post(MatchChat, _emre.Token, new { text = "üç" });
        await Post(With(_mert.Id), _ahmet.Token, new { text = "dört" });
        await Post(With(_can.Id), _ahmet.Token, new { text = "Can'a" });
        await using var ahmet = await OpenAsync(_ahmet.Token);
        await using var emre = await OpenAsync(_emre.Token);

        await Post("/api/me/messages/delivered", _mert.Token, null);
        await Post("/api/me/messages/delivered", _mert.Token, null); // yeni ulaşan yok
        await Post(MatchChat, _mert.Token, new { text = "son" });

        var heard = new[] { (await ahmet.NextAsync()).GetRawText(), (await ahmet.NextAsync()).GetRawText() };
        Assert.Contains($$"""{"change":"Delivered","matchId":"{{_match}}","friendId":null,"messageId":null}""", heard);
        Assert.Contains($$"""{"change":"Delivered","matchId":null,"friendId":"{{_mert.Id}}","messageId":null}""", heard);
        Assert.Equal("Message", Change(await ahmet.NextAsync()));
        Assert.Equal("Delivered", Change(await emre.NextAsync()));
        Assert.Equal("Message", Change(await emre.NextAsync()));
    }

    /// <summary>Silinen mesajın "görüldü"sü yok; okunması yazana haber değil.</summary>
    [Fact]
    public async Task ReadingADeletedMessage_IsSilent()
    {
        await Post(MatchChat, _ahmet.Token, new { text = "bir" });
        await Post(With(_mert.Id), _ahmet.Token, new { text = "iki" });
        foreach (var id in await _scene.QueryAsync(c => c.ChatMessages.Where(m => m.SenderId == _ahmet.Id).Select(m => m.Id).ToListAsync()))
        {
            Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", $"/api/messages/{id}", _ahmet.Token)).StatusCode);
        }

        await using var ahmet = await OpenAsync(_ahmet.Token);
        await Post($"{MatchChat}/read", _mert.Token, new { });
        await Post($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await Post(MatchChat, _mert.Token, new { text = "üç" });

        Assert.Equal("Message", Change(await ahmet.NextAsync()));
    }

    /// <summary>Ekranda "Görüldü" çıkmasa da sinyal gitseydi, bağlantıyı izleyen Ahmet Mert'in okuduğunu yine anlardı.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithReceiptsOffOnEitherSide_ReadingIsSilent(bool readerTurnsOff)
    {
        var (name, last, token) = readerTurnsOff ? ("Mert", "Kaya", _mert.Token) : ("Ahmet", "Yılmaz", _ahmet.Token);
        var saved = await _scene.SendAsync("PUT", "/api/me/profile", token, new
        {
            firstName = name, lastName = last, preferredPosition = "Forward", side = "Any",
            preferredDistrictId = fixture.SeededDistrictId, readReceipts = false,
        });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        await Post(MatchChat, _ahmet.Token, new { text = "bir" });
        await Post(With(_mert.Id), _ahmet.Token, new { text = "iki" });
        await using var ahmet = await OpenAsync(_ahmet.Token);

        await Post($"{MatchChat}/read", _mert.Token, new { });
        await Post($"{With(_ahmet.Id)}/read", _mert.Token, new { });
        await Post(MatchChat, _mert.Token, new { text = "üç" });

        Assert.Equal("Message", Change(await ahmet.NextAsync()));
    }

    [Fact]
    public async Task WithoutAValidToken_ThereIsNoConnection()
    {
        var expired = TestTokens.Create(
            _scene.Factory, new Dictionary<string, object> { ["sub"] = _ahmet.Id.ToString() },
            DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddHours(-1));

        foreach (var token in new[] { null, "bozuk", expired })
        {
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(token));
            Assert.Contains("401", failure.Message);
        }
    }

    /// <summary>Adresteki token başka hiçbir uçta geçmez: yoksa bir bağlantıyı paylaşan oturumunu da paylaşmış olurdu.</summary>
    [Theory]
    [InlineData("/api/me")]
    [InlineData("/api/live/negotiate")]
    [InlineData("/api/live/x")]
    public async Task ATokenInTheAddress_WorksNowhereElse(string path) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.SendAsync("GET", $"{path}?access_token={_ahmet.Token}", null)).StatusCode);

    [Fact]
    public async Task TheConnection_EndsWithItsToken()
    {
        var token = TestTokens.Create(
            _scene.Factory, new Dictionary<string, object> { ["sub"] = _ahmet.Id.ToString() }, expires: DateTimeOffset.UtcNow.AddSeconds(3));

        await using var socket = await OpenAsync(token);

        await socket.Closed.WaitAsync(TimeSpan.FromSeconds(20));
    }

    /// <summary>Uygulamanın kendi log ayarıyla: token adreste gider ama hiçbir satıra düşmez.</summary>
    [Fact]
    public async Task TheToken_IsNotLogged()
    {
        using var log = new ListLoggerProvider();
        await using var factory = fixture.CreateFactory(builder => builder.ConfigureLogging(logging => logging.AddProvider(log)));
        var token = TestTokens.Create(factory, new Dictionary<string, object> { ["sub"] = _ahmet.Id.ToString() });

        await using (await LiveSocket.ConnectAsync(factory, token))
        {
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => LiveSocket.ConnectAsync(factory, token + "x"));

        Assert.NotEmpty(log.Entries);
        Assert.DoesNotContain(log.Entries, e =>
            $"{e.Message} {e.State} {e.Exception}".Contains(token, StringComparison.Ordinal) || $"{e.Message} {e.State}".Contains("access_token", StringComparison.Ordinal));
    }

    private Task<LiveSocket> OpenAsync(string? token) => LiveSocket.ConnectAsync(_scene.Factory, token);

    private static string? Change(JsonElement signal) => signal.GetProperty("change").GetString();

    private static Guid Friend(JsonElement signal) => signal.GetProperty("friendId").GetGuid();

    private async Task Post(string url, string token, object? body)
    {
        _scene.Clock.Advance(TimeSpan.FromMilliseconds(1));
        var response = await _scene.SendAsync("POST", url, token, body);
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }
}
