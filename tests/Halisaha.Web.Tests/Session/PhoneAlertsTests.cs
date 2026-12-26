using System.Net;
using System.Text.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Device;
using Halisaha.Web.Matches;
using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Session;

/// <summary>Telefon bildirimi, istemci tarafı: açma, sinyali okuyup gösterme, oturum bitince susma. Sunucu tarafı PhoneAlertEndpointTests'te.</summary>
public sealed class PhoneAlertsTests : IDisposable
{
    private const string Register = "POST api/mobile/phone";
    private const string Read = "POST api/mobile/phone/alerts";
    private const string Forget = "POST api/mobile/phone/forget";
    private const string Quiet = """{"now":"2026-12-04T12:00:00+00:00","notifications":[],"chats":[]}""";
    private const string Friend = "aaaaaaaa-1111-4c4c-9d9d-121212121212";
    private const string Match = "7b7b7b7b-1111-4c4c-9d9d-121212121212";

    private readonly FakeApi _api = new();
    private readonly FakePhone _phone = new();
    private readonly FakeVault _vault = new() { Token = "oturum" };
    private readonly AccessTokenStore _tokens = new();
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));
    private readonly PhoneAlerts _alerts;
    private readonly Guid _ahmet = Guid.NewGuid();

    public PhoneAlertsTests()
    {
        _alerts = new PhoneAlerts(_api.Client(), _phone, _vault, _tokens, _clock);
        _api.On("GET api/auth/options", HttpStatusCode.OK, """{"google":true,"phoneAlerts":true}""");
        _api.On(Register, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        _api.On(Forget, () => new HttpResponseMessage(HttpStatusCode.NoContent));
        _api.On(Read, HttpStatusCode.OK, Quiet);
        SignIn(_ahmet);
    }

    public void Dispose() => _alerts.Dispose();

    private void SignIn(Guid user) => _tokens.Set(new AuthResponse(user, "access", 900));

    private int Count(string route) => _api.Routes.Count(r => r == route);

    private static string Chat(string text, string at, int unread = 1, bool roster = false) =>
        $$"""{"matchId":{{(roster ? $"\"{Match}\"" : "null")}},"friendId":{{(roster ? "null" : $"\"{Friend}\"")}},"title":"{{(roster ? "Moda Halısaha" : "Mert Kaya")}}","sender":"Mert K.","text":"{{text}}","unread":{{unread}},"at":"{{at}}"}""";

    private static string Bell(string id, string type) =>
        $$"""{"id":"{{id}}","type":"{{type}}","matchId":"{{Match}}","actorName":"Mert K.","matchStartsAt":"2026-12-04T17:00:00+00:00","venueName":"Moda Halısaha","createdAt":"2026-12-04T12:01:00+00:00","isRead":false}""";

    private void Answer(string notifications, string chats) =>
        _api.On(Read, HttpStatusCode.OK, $$"""{"now":"2026-12-04T12:05:00+00:00","notifications":[{{notifications}}],"chats":[{{chats}}]}""");

    [Fact]
    public async Task TurningOn_AsksThePhone_RegistersThisSession_AndStartsFromNow()
    {
        Assert.Equal(PhoneAlertState.Off, await _alerts.StateAsync());

        Assert.Equal(TurnOnOutcome.On, await _alerts.TurnOnAsync());

        Assert.Equal(PhoneAlertState.On, await _alerts.StateAsync());
        var body = JsonDocument.Parse(_api.Requests.Single(r => r.Route == Register).Body!).RootElement;
        Assert.Equal(("oturum", "adres-1"), (body.GetProperty("refreshToken").GetString(), body.GetProperty("address").GetString()));
        Assert.Equal(43, body.GetProperty("key").GetString()!.Length); // sunucunun istediği uzunluk
        Assert.Equal(body.GetProperty("key").GetString(), _phone.Store[PhoneAlerts.KeyName]);
        Assert.StartsWith("2026-12-04T12:00:00", _phone.Store[PhoneAlerts.SinceName]);
        Assert.Empty(_phone.Shown); // birikmiş eskiler yağmaz
    }

    [Fact]
    public async Task ADeniedPermission_OrNoAddress_TurnsNothingOn()
    {
        _phone.WillAllow = false;
        Assert.Equal(TurnOnOutcome.Denied, await _alerts.TurnOnAsync());

        (_phone.WillAllow, _phone.Address) = (true, null);
        Assert.Equal(TurnOnOutcome.Failed, await _alerts.TurnOnAsync());

        Assert.Equal(0, Count(Register));
        Assert.Empty(_phone.Store);
        Assert.Equal(PhoneAlertState.Off, await _alerts.StateAsync());
    }

    /// <summary>Tam o sırada oturum yenilenirse okunan token harcanmış olur; depodaki yenisiyle bir kez daha denenir.</summary>
    [Fact]
    public async Task WhenTheSessionWasJustRenewed_ItTriesOnceMoreWithTheNewToken()
    {
        _api.On(Register, () =>
        {
            var old = _vault.Token == "oturum";
            _vault.Token = "yeni";
            return old ? FakeApi.Problem(HttpStatusCode.Unauthorized, "auth.refresh_invalid") : new HttpResponseMessage(HttpStatusCode.NoContent);
        });

        Assert.Equal(TurnOnOutcome.On, await _alerts.TurnOnAsync());
        Assert.Contains("\"yeni\"", _api.Requests.Last(r => r.Route == Register).Body);
    }

    [Fact]
    public async Task ASignal_ShowsWhatHappened_WithNamesAndText_AndOnlyOnce()
    {
        await _alerts.TurnOnAsync();
        Answer(
            Bell("11111111-1111-4c4c-9d9d-121212121212", "InvitationReceived"),
            Chat("Akşam geliyor musun?", "2026-12-04T12:02:00+00:00") + "," + Chat("Top bende", "2026-12-04T12:03:00+00:00", unread: 3, roster: true));

        await _alerts.ReceiveAsync();
        await _alerts.ReceiveAsync();

        Assert.Equal(
            [
                (PhoneAlertChannel.Matches, "Mert K. seni maçına davet etti", "Bugün 20:00 · Moda Halısaha", $"/matches/{Match}"),
                (PhoneAlertChannel.Messages, "Mert Kaya", "Akşam geliyor musun?", $"/friends/{Friend}/messages"),
                (PhoneAlertChannel.RosterChat, "Kadro: Moda Halısaha (3)", "Mert K.: Top bende", $"/matches/{Match}/chat"),
            ],
            _phone.Shown.Select(a => (a.Channel, a.Title, a.Text, a.Page)));
        Assert.Contains("2026-12-04T12:04:30", _api.Requests[^1].Body); // sunucunun saatinden, 30 saniye paylı
    }

    /// <summary>Kadro sohbetindeki yeni mesaj eski bildirimin yerine geçer; telefonda yirmi satır birikmez.</summary>
    [Fact]
    public async Task TheNextMessageInAChat_ReplacesTheLastOne()
    {
        await _alerts.TurnOnAsync();
        Answer("", Chat("bir", "2026-12-04T12:02:00+00:00", 1, roster: true));
        await _alerts.ReceiveAsync();
        Answer("", Chat("iki", "2026-12-04T12:03:00+00:00", 2, roster: true));
        await _alerts.ReceiveAsync();

        Assert.Equal(["Mert K.: bir", "Mert K.: iki"], _phone.Shown.Select(a => a.Text));
        Assert.Single(_phone.Shown.Select(a => a.Tag).Distinct());
    }

    [Fact]
    public async Task WhileTheAppIsOpen_NothingPops_AndItDoesNotPopLaterEither()
    {
        await _alerts.TurnOnAsync();
        Answer("", Chat("gördüm", "2026-12-04T12:02:00+00:00"));
        _phone.IsAppOpen = true;
        await _alerts.ReceiveAsync();
        _phone.IsAppOpen = false;
        await _alerts.ReceiveAsync();

        Assert.Empty(_phone.Shown);
    }

    [Fact]
    public async Task WhenTheServerCannotBeRead_ItSaysThereIsSomething_AndTheDetailsComeWithTheNextSignal()
    {
        await _alerts.TurnOnAsync();
        _api.Offline = true;
        await _alerts.ReceiveAsync();
        Assert.Equal(("Topçu Lazım", "Yeni bir bildirimin var"), (_phone.Shown.Single().Title, _phone.Shown.Single().Text));

        _api.Offline = false;
        Answer("", Chat("selam", "2026-12-04T12:02:00+00:00"));
        await _alerts.ReceiveAsync();
        Assert.Equal("selam", _phone.Shown[^1].Text);
    }

    /// <summary>Uygulama öne geldi: içerik zaten ekranda. İzin bu arada telefon ayarlarından verildiyse kayıt da şimdi yapılır.</summary>
    [Fact]
    public async Task ComingBackToTheApp_ClearsTheScreen_AndNoticesANewPermission()
    {
        await _alerts.TurnOnAsync();
        _tokens.Clear();
        _phone.IsAllowed = false;
        SignIn(_ahmet);
        await _alerts.Background;
        Assert.Equal(1, Count(Register));

        _phone.Show(new PhoneAlert("x", PhoneAlertChannel.Matches, "a", "b", "/home", default));
        _phone.IsAllowed = true;
        _alerts.Resumed();
        await _alerts.Background;
        Assert.Empty(_phone.Shown);
        Assert.Equal(2, Count(Register));
    }

    [Fact]
    public async Task SigningOut_ForgetsTheKey_AndRemovesWhatIsOnTheScreen()
    {
        await _alerts.TurnOnAsync();
        Answer("", Chat("özel", "2026-12-04T12:02:00+00:00"));
        await _alerts.ReceiveAsync();

        _tokens.Clear();
        await _alerts.Background;
        await _alerts.ReceiveAsync();

        Assert.Empty(_phone.Shown);
        Assert.Equal([PhoneAlerts.OwnerName], _phone.Store.Keys);
    }

    /// <summary>Çıkış, okuma sürerken oldu: Ahmet'in mesajı, çıktıktan sonra ekrana düşmemeli.</summary>
    [Fact]
    public async Task SigningOutWhileReading_ShowsNothing()
    {
        await _alerts.TurnOnAsync();
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _api.OnAsync(Read, () => answer.Task);
        var receiving = _alerts.ReceiveAsync();
        _tokens.Clear();
        await _alerts.Background;
        answer.SetResult(FakeApi.Json(HttpStatusCode.OK, $$"""{"now":"2026-12-04T12:05:00+00:00","notifications":[],"chats":[{{Chat("özel", "2026-12-04T12:02:00+00:00")}}]}"""));
        await receiving;

        Assert.Empty(_phone.Shown);
    }

    [Fact]
    public async Task ReturningToTheSameAccount_KeepsTheChoice_ButAnotherPersonStartsOff()
    {
        await _alerts.TurnOnAsync();
        _tokens.Clear();
        await _alerts.Background;

        SignIn(Guid.NewGuid());
        await _alerts.Background;
        Assert.Equal((PhoneAlertState.Off, 1), (await _alerts.StateAsync(), Count(Register)));

        _tokens.Clear();
        SignIn(_ahmet);
        await _alerts.Background;
        Assert.Equal((PhoneAlertState.On, 2), (await _alerts.StateAsync(), Count(Register)));
        Assert.True(_phone.Store.ContainsKey(PhoneAlerts.KeyName));

        SignIn(_ahmet); // 15 dakikada bir gelen yenileme: yeniden kaydetmez
        await _alerts.Background;
        Assert.Equal(2, Count(Register));
    }

    [Fact]
    public async Task ANewFirebaseAddress_IsRegisteredWithTheSameKey()
    {
        await _alerts.TurnOnAsync();
        _phone.Address = "adres-2";
        await _alerts.ResyncAsync();

        var bodies = _api.Requests.Where(r => r.Route == Register).Select(r => JsonDocument.Parse(r.Body!).RootElement).ToList();
        Assert.Equal("adres-2", bodies[1].GetProperty("address").GetString());
        Assert.Equal(bodies[0].GetProperty("key").GetString(), bodies[1].GetProperty("key").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TurningOff_WorksWithoutInternetToo(bool offline)
    {
        await _alerts.TurnOnAsync();
        _api.Offline = offline;
        await _alerts.TurnOffAsync();
        await _alerts.ReceiveAsync();

        Assert.Empty(_phone.Store);
        Assert.Null(_phone.Address);
        Assert.Equal(1, Count(Forget));
        Assert.Equal(1, Count(Read)); // yalnızca açarkenki
    }

    [Fact]
    public async Task ASessionEndedElsewhere_SilencesThePhone()
    {
        await _alerts.TurnOnAsync();
        _api.On(Read, () => FakeApi.Problem(HttpStatusCode.Unauthorized, "phone.unknown"));
        await _alerts.ReceiveAsync();

        Assert.Empty(_phone.Shown);
        Assert.False(_phone.Store.ContainsKey(PhoneAlerts.KeyName));
    }

    [Fact]
    public async Task ItIsOfferedOnlyWhereItCanWork_AndNotNowMeansTwoWeeks()
    {
        Assert.True(await _alerts.ShouldOfferAsync());
        await _alerts.NotNowAsync();
        Assert.False(await _alerts.ShouldOfferAsync());
        _clock.Now += TimeSpan.FromDays(15);
        Assert.True(await _alerts.ShouldOfferAsync());

        await _alerts.TurnOnAsync();
        Assert.False(await _alerts.ShouldOfferAsync());
        _phone.IsAllowed = false; // telefonun ayarlarından kapattı
        Assert.Equal(PhoneAlertState.Blocked, await _alerts.StateAsync());
        _phone.IsSupported = false;
        Assert.Equal(PhoneAlertState.Unavailable, await _alerts.StateAsync());
    }

    [Theory]
    [InlineData("""{"google":true}""")] // bildirimi bilmeyen eski sunucu
    [InlineData("""{"google":true,"phoneAlerts":false}""")]
    public async Task AServerWithoutIt_HidesTheFeature(string options)
    {
        _api.On("GET api/auth/options", HttpStatusCode.OK, options);
        Assert.Equal(PhoneAlertState.Unavailable, await _alerts.StateAsync());
    }

    /// <summary>Her tür bir kanala düşer; yeni tür eklenince burada bakılsın.</summary>
    [Fact]
    public void EveryKind_HasItsChannel()
    {
        var channels = Enum.GetValues<NotificationType>().ToLookup(PhoneAlertText.Channel);
        Assert.Equal([NotificationType.FriendRequestReceived, NotificationType.FriendRequestAccepted, NotificationType.FriendLinkJoined], channels[PhoneAlertChannel.Friends]);
        Assert.Equal((26, 24), (channels[PhoneAlertChannel.Matches].Count(), channels[PhoneAlertChannel.Teams].Count()));
        Assert.Contains(NotificationType.OpponentFound, channels[PhoneAlertChannel.Teams]);
        Assert.Contains(NotificationType.SquadRosterChosen, channels[PhoneAlertChannel.Matches]);
    }

    [Fact]
    public void AnAlert_DoesNotPrintNamesOrText() =>
        Assert.DoesNotContain("gizli", new PhoneAlert("gizli", PhoneAlertChannel.Messages, "gizli", "gizli", "/gizli", default).ToString());
}
