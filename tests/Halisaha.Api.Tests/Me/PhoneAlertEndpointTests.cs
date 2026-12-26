using System.Buffers.Text;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Halisaha.Api.Notifications;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Telefon bildirimi uçtan uca; yalnızca Firebase sahte. Ahmet'in maçında Mert kadroda, ikisi arkadaş. Uçlar <c>[AllowAnonymous]</c>
/// olduğu için ağırlık olumsuz durumlarda: oturumu biten telefon ne sinyal alır ne okur.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PhoneAlertEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Phone = "/api/mobile/phone";
    private const string Auth = "/api/mobile/auth";

    private readonly FirebaseStub _firebase = new();
    private MatchScenario _scene = null!;
    private Player _ahmet = null!;
    private Player _mert = null!;
    private Guid _match;

    private sealed record Player(Guid Id, string Email, string Token, string Refresh);

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture, _firebase.Configure);
        _ahmet = await RegisterAsync("Ahmet", "Yılmaz");
        _mert = await RegisterAsync("Mert", "Kaya");
        _match = await _scene.CreateMatchAsync(_ahmet.Token);
        await _scene.JoinAsync(_match, _ahmet.Token, _mert.Token);
        await _scene.MakeFriendsAsync(_ahmet.Token, _mert.Token);
    }

    public async Task DisposeAsync()
    {
        await _scene.DisposeAsync();
        _firebase.Dispose();
    }

    /// <summary>Hazırlığın kendi bildirimleri (arkadaşlık, kadro) kuyruktan geçsin; telefon kaydından önce çağrılır.</summary>
    private static Task SettleAsync() => Task.Delay(TimeSpan.FromSeconds(3));

    private static string NewKey() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    private static string NewAddress() => $"adres-{Guid.NewGuid():N}";

    private async Task<Player> RegisterAsync(string first, string last)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var response = await _scene.Client.PostAsJsonAsync($"{Auth}/register", new
        {
            email, password = SessionCookies.Password, firstName = first, lastName = last,
            preferredPosition = "Forward", skillLevel = 3, preferredDistrictId = fixture.SeededDistrictId, isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return Read(email, (await MatchScenario.ReadJsonAsync(response)).RootElement);
    }

    private static Player Read(string email, JsonElement session) => new(
        session.GetProperty("userId").GetGuid(), email, session.GetProperty("accessToken").GetString()!, session.GetProperty("refreshToken").GetString()!);

    private async Task<Player> LoginAsync(Player player)
    {
        var response = await _scene.Client.PostAsJsonAsync($"{Auth}/login", new { email = player.Email, password = SessionCookies.Password });
        return Read(player.Email, (await MatchScenario.ReadJsonAsync(response)).RootElement);
    }

    private Task<HttpResponseMessage> PostAsync(string path, object body) => _scene.Client.PostAsJsonAsync(Phone + path, body);

    private async Task<(string Address, string Key)> TurnOnAsync(Player player)
    {
        var (address, key) = (NewAddress(), NewKey());
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync("", new { refreshToken = player.Refresh, address, key })).StatusCode);
        return (address, key);
    }

    private async Task<JsonElement> ReadAsync(string key, DateTimeOffset? since = null)
    {
        var response = await PostAsync("/alerts", new { key, since });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        return (await MatchScenario.ReadJsonAsync(response)).RootElement.Clone();
    }

    private async Task AssertUnknownAsync(string key) =>
        (await MatchScenario.AssertProblemAsync(await PostAsync("/alerts", new { key }), HttpStatusCode.Unauthorized, "phone.unknown")).Dispose();

    private async Task WriteAsync(string url, Player from, string text) =>
        Assert.True((await _scene.SendAsync("POST", url, from.Token, new { text })).IsSuccessStatusCode);

    private Task DirectAsync(Player from, Player to, string text) => WriteAsync($"/api/me/friends/{to.Id}/messages", from, text);

    /// <summary>Google'ın gördüğünün tamamı: adres ve "new". Kim, ne, hangi maç yok; bu, KVKK metninde verilen söz.</summary>
    [Fact]
    public async Task AMessage_WakesTheFriendsPhone_AndGoogleSeesNothingButTheAddress()
    {
        await SettleAsync();
        var phone = await TurnOnAsync(_mert);
        var mine = await TurnOnAsync(_ahmet);

        await DirectAsync(_ahmet, _mert, "akşam geliyor musun");

        Assert.Equal([phone.Address], await _firebase.WaitAsync(1)); // yazanın telefonu çalmaz
        Assert.Equal(
            """{"message":{"token":"ADRES","data":{"kind":"new"},"android":{"priority":"HIGH","ttl":"86400s","collapse_key":"new"}}}"""
                .Replace("ADRES", phone.Address, StringComparison.Ordinal),
            Assert.Single(_firebase.Sent));
        var chat = Assert.Single((await ReadAsync(phone.Key)).GetProperty("chats").EnumerateArray());
        Assert.Equal((_ahmet.Id, "akşam geliyor musun", 1),
            (chat.GetProperty("friendId").GetGuid(), chat.GetProperty("text").GetString(), chat.GetProperty("unread").GetInt32()));
        Assert.Empty((await ReadAsync(mine.Key)).GetProperty("chats").EnumerateArray());
    }

    [Fact]
    public async Task TheAccessToken_IsSignedByTheServiceAccount_AndReused()
    {
        await TurnOnAsync(_mert);
        await DirectAsync(_ahmet, _mert, "bir");
        await _firebase.WaitAsync(1);
        await DirectAsync(_ahmet, _mert, "iki");
        await _firebase.WaitAsync(2);

        var form = QueryHelpers.ParseQuery(Assert.Single(_firebase.TokenForms));
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var claims = handler.ValidateToken(form["assertion"], new TokenValidationParameters
        {
            ValidIssuer = "push@stub", ValidAudience = "https://oauth2.googleapis.com/token", ValidateLifetime = false,
            IssuerSigningKey = new RsaSecurityKey(_firebase.Key),
        }, out _);
        Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", claims.FindFirst("scope")!.Value);
    }

    /// <summary>Kadroya yazılan üç mesaj tek sinyal: telefon üç kere uyanmaz.</summary>
    [Fact]
    public async Task ThreeQuickMessagesToTheRoster_AreOneSignal()
    {
        await SettleAsync();
        var phone = await TurnOnAsync(_mert);
        foreach (var text in new[] { "bir", "iki", "üç" })
        {
            _scene.Clock.Advance(TimeSpan.FromSeconds(1)); // aynı ana düşerlerse "son mesaj" belirsiz
            await WriteAsync($"/api/matches/{_match}/messages", _ahmet, text);
        }

        await _firebase.WaitAsync(1);
        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.InRange(_firebase.Sent.Count, 1, 2); // ikinci pencereye taşan olabilir, üç olmaz
        var chat = Assert.Single((await ReadAsync(phone.Key)).GetProperty("chats").EnumerateArray());
        Assert.Equal((_match, "üç", 3), (chat.GetProperty("matchId").GetGuid(), chat.GetProperty("text").GetString(), chat.GetProperty("unread").GetInt32()));
    }

    /// <summary>Mesajlar gibi zildeki her olay da: burada maçın iptali.</summary>
    [Fact]
    public async Task ABellNotification_WakesThePhoneToo_AndReadingItDoesNotMarkItRead()
    {
        await SettleAsync();
        var phone = await TurnOnAsync(_mert);
        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        var since = _scene.Clock.GetUtcNow();

        Assert.True((await _scene.SendAsync("POST", $"/api/matches/{_match}/cancel", _ahmet.Token)).IsSuccessStatusCode);

        Assert.Equal([phone.Address], await _firebase.WaitAsync(1));
        var first = await ReadAsync(phone.Key, since);
        Assert.Equal("MatchCancelled", Assert.Single(first.GetProperty("notifications").EnumerateArray()).GetProperty("type").GetString());
        Assert.Single((await ReadAsync(phone.Key, since)).GetProperty("notifications").EnumerateArray());

        _scene.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty((await ReadAsync(phone.Key, first.GetProperty("now").GetDateTimeOffset().AddSeconds(1))).GetProperty("notifications").EnumerateArray());
    }

    [Fact]
    public async Task WhatIsAlreadyRead_OrOlderThanADay_IsNotRepeated()
    {
        var phone = await TurnOnAsync(_mert);
        await DirectAsync(_ahmet, _mert, "selam");
        Assert.NotEmpty((await ReadAsync(phone.Key)).GetProperty("notifications").EnumerateArray());

        Assert.True((await _scene.SendAsync("POST", $"/api/me/friends/{_ahmet.Id}/messages/read", _mert.Token, new { })).IsSuccessStatusCode);
        Assert.Empty((await ReadAsync(phone.Key)).GetProperty("chats").EnumerateArray());

        _scene.Clock.Advance(TimeSpan.FromHours(25));
        Assert.Empty((await ReadAsync(phone.Key, _scene.Clock.GetUtcNow().AddDays(-10))).GetProperty("notifications").EnumerateArray());
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("password")]
    [InlineData("suspend")]
    [InlineData("delete")]
    [InlineData("forget")]
    public async Task WhenTheSessionEnds_ThePhoneNeitherRingsNorReads(string how)
    {
        await SettleAsync();
        var phone = await TurnOnAsync(_mert);
        var witness = await TurnOnAsync(how == "password" ? await LoginAsync(_ahmet) : _ahmet);
        var tablet = how == "password" ? await LoginAsync(_mert) : _mert;
        var response = how switch
        {
            "logout" => await _scene.Client.PostAsJsonAsync($"{Auth}/logout", new { refreshToken = _mert.Refresh }),
            "password" => await _scene.SendAsync("POST", $"{Auth}/password", tablet.Token,
                new { currentPassword = SessionCookies.Password, newPassword = "yenihalisaha2", refreshToken = tablet.Refresh }),
            "delete" => await _scene.SendAsync("POST", "/api/me/deletion", _mert.Token, new { password = SessionCookies.Password }),
            "forget" => await PostAsync("/forget", new { key = phone.Key }),
            _ => await SuspendAsync(_mert),
        };
        Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString());

        await AssertUnknownAsync(phone.Key);
        if (how != "delete")
        {
            var signals = _scene.Services.GetRequiredService<Halisaha.Application.Abstractions.Phones.IPhoneSignals>();
            signals.Notify([_mert.Id, _ahmet.Id]);
            Assert.Equal([witness.Address], await _firebase.WaitAsync(1));
        }

        await new NotificationCleanupService(
            _scene.Services.GetRequiredService<IServiceScopeFactory>(), _scene.Services.GetRequiredService<ILogger<NotificationCleanupService>>())
            .RunOnceAsync(CancellationToken.None);
        Assert.Equal(0, await _scene.QueryAsync(c => c.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM "PhoneDevices" WHERE "Address" = {phone.Address}""").SingleAsync()));
    }

    private async Task<HttpResponseMessage> SuspendAsync(Player player)
    {
        var admin = await RegisterAsync("Yönetici", "Kişi");
        await fixture.MakeAdminAsync(admin.Id);
        return await _scene.SendAsync("POST", $"/api/admin/users/{player.Id}/suspension", (await LoginAsync(admin)).Token, new { note = "deneme" });
    }

    /// <summary>Aynı telefonda Mert çıkmadan Ahmet girdi: telefon artık yalnızca Ahmet'e çalar, Mert'in anahtarı ölür.</summary>
    [Fact]
    public async Task ThePhoneRingsForWhoeverSignedInLast()
    {
        var phone = await TurnOnAsync(_mert);
        var key = NewKey();
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync("", new { refreshToken = _ahmet.Refresh, address = phone.Address, key })).StatusCode);

        await AssertUnknownAsync(phone.Key);
        await DirectAsync(_mert, _ahmet, "sana");
        await _firebase.WaitAsync(1);
        Assert.Equal("sana", Assert.Single((await ReadAsync(key)).GetProperty("chats").EnumerateArray()).GetProperty("text").GetString());
    }

    [Fact]
    public async Task RegisteringNeedsALiveSession_AndDoesNotSpendItsToken()
    {
        var (address, key) = (NewAddress(), NewKey());
        foreach (var refreshToken in new[] { "", "uydurma", _mert.Token })
        {
            await MatchScenario.AssertProblemAsync(await PostAsync("", new { refreshToken, address, key }), HttpStatusCode.Unauthorized, "auth.refresh_invalid");
        }

        foreach (var body in new object[]
        {
            new { }, new { refreshToken = _mert.Refresh, address, key = "kısa" }, new { refreshToken = _mert.Refresh, address = new string('a', 1025), key },
        })
        {
            await MatchScenario.AssertProblemAsync(await PostAsync("", body), HttpStatusCode.BadRequest, "phone.invalid");
        }

        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync("", new { refreshToken = _mert.Refresh, address, key })).StatusCode);
        var refreshed = await _scene.Client.PostAsJsonAsync($"{Auth}/refresh", new { refreshToken = _mert.Refresh });
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync("/alerts", new { key })).StatusCode); // yenileme telefonu düşürmez

        // Harcanmış token'la (ör. eski bir yedekten) kimse kendi telefonunu bu oturuma bağlayamaz.
        await MatchScenario.AssertProblemAsync(
            await PostAsync("", new { refreshToken = _mert.Refresh, address = NewAddress(), key = NewKey() }), HttpStatusCode.Unauthorized, "auth.refresh_invalid");
        Assert.Equal(HttpStatusCode.OK, (await PostAsync("/alerts", new { key })).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("uydurma")]
    public async Task AnUnknownKey_ReadsNothing_AndForgettingItIsQuiet(string key)
    {
        await AssertUnknownAsync(key);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync("/forget", new { key })).StatusCode);
    }

    [Fact]
    public async Task ARemovedApp_IsForgotten_ButAWrongProjectForgetsNoOne()
    {
        static HttpResponseMessage NotFound(string code) => new(HttpStatusCode.NotFound)
        {
            Content = new StringContent("""{"error":{"code":404,"status":"NOT_FOUND","details":[{"errorCode":"KOD"}]}}""".Replace("KOD", code, StringComparison.Ordinal)),
        };
        var phone = await TurnOnAsync(_mert);
        _firebase.Answer = _ => NotFound("NOT_FOUND");
        await DirectAsync(_ahmet, _mert, "bir");
        await _firebase.WaitAsync(1);
        await ReadAsync(phone.Key);

        _firebase.Answer = _ => NotFound("UNREGISTERED");
        await DirectAsync(_ahmet, _mert, "iki");
        await _firebase.WaitAsync(2);
        for (var i = 0; i < 50 && (await PostAsync("/alerts", new { key = phone.Key })).StatusCode == HttpStatusCode.OK; i++)
        {
            await Task.Delay(100);
        }

        await AssertUnknownAsync(phone.Key);
    }

    /// <summary>Ayar yokken adres toplanmaz, mesajlaşma aynen sürer; istemci bunu <c>options</c>'tan bilir.</summary>
    [Fact]
    public async Task WithoutFirebase_NoPhoneIsStored_AndTheAppKnows()
    {
        await using var scene = new MatchScenario(fixture);
        var body = new { refreshToken = _mert.Refresh, address = NewAddress(), key = NewKey() };

        await MatchScenario.AssertProblemAsync(await scene.Client.PostAsJsonAsync(Phone, body), HttpStatusCode.ServiceUnavailable, "phone.alerts_unavailable");
        Assert.False((await scene.Client.GetFromJsonAsync<JsonElement>("/api/auth/options")).GetProperty("phoneAlerts").GetBoolean());
        Assert.True((await _scene.Client.GetFromJsonAsync<JsonElement>("/api/auth/options")).GetProperty("phoneAlerts").GetBoolean());
    }

    [Theory]
    [InlineData("bozuk")]
    [InlineData("e30=")] // {}
    public void ABrokenServiceAccount_StopsTheStart(string value)
    {
        using var factory = fixture.CreateFactory(b => b.UseSetting("Push:ServiceAccount", value));
        var failure = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("Push:ServiceAccount", failure.Message);
    }

    [Fact]
    public async Task TheEndpoints_ShareAnIpQuota()
    {
        await using var factory = fixture.CreateFactory(b => b.UseSetting("RateLimiting:PhoneAlert:PermitLimit", "1"));
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"{Phone}/forget", new { key = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync($"{Phone}/alerts", new { key = "x" })).StatusCode);
    }

    [Fact]
    public void TheContracts_DoNotPrintSecrets()
    {
        var printed = $"{new Contracts.Phones.RegisterPhoneRequest("gizli", "gizli", "gizli")}{new Contracts.Phones.PhoneKeyRequest("gizli")}"
            + $"{new Contracts.Phones.ReadPhoneAlertsRequest("gizli", null)}{new Contracts.Phones.RegisterPhoneRequest("gizli", "gizli", "gizli").ToCommand()}"
            + new Contracts.Phones.PhoneChatResponse(null, null, "gizli", "gizli", "gizli", 1, default);
        Assert.DoesNotContain("gizli", printed);
    }
}
