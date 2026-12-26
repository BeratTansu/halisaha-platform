using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Device;
using Halisaha.Web.Matches;

namespace Halisaha.Web.Session;

public enum PhoneAlertState
{
    /// <summary>Sunucuda ya da bu pakette ayar yok: hiçbir şey gösterilmez.</summary>
    Unavailable,

    Off,

    /// <summary>Kişi açmıştı ama telefonunun ayarlarından izin kapatılmış.</summary>
    Blocked,

    On,
}

public enum TurnOnOutcome
{
    On,
    Denied,
    Failed,
}

/// <summary>Sinyalden sonra okunan cevap.</summary>
public sealed record PhoneAlertsPage(DateTimeOffset Now, List<Notification> Notifications, List<PhoneChat> Chats);

public sealed record PhoneChat(Guid? MatchId, Guid? FriendId, string Title, string Sender, string Text, int Unread, DateTimeOffset At);

/// <summary>
/// Telefon bildirimi. Google'dan gelen sinyal boştur; bu sınıf ne olduğunu bizim sunucudan, telefonun kendi anahtarıyla okur ve gösterir.
/// Oturum anahtarına dokunmaz: uygulama kapalıyken gelen sinyal, açık uygulamayla aynı anda oturum yenileyip onu düşürmesin.
/// Açma kararı kişiye aittir: aynı telefonda başkası girerse onun için kapalı başlar.
/// </summary>
public sealed class PhoneAlerts : IDisposable
{
    public const string OwnerName = "alerts_owner";
    public const string KeyName = "alerts_key";
    public const string SinceName = "alerts_since";
    public const string ShownName = "alerts_shown";
    public const string LaterName = "alerts_later";

    /// <summary>"Şimdi değil" diyene bu kadar süre yeniden sorulmaz.</summary>
    public static readonly TimeSpan Later = TimeSpan.FromDays(14);

    /// <summary>Tam okuma anında yazılmakta olan bildirim kaçmasın; iki kez gelen <see cref="ShownName"/> ile elenir.</summary>
    private static readonly TimeSpan Overlap = TimeSpan.FromSeconds(30);

    private const int Remembered = 100;

    private readonly HttpClient http;
    private readonly IPhoneAlertPlatform phone;
    private readonly IRefreshTokenVault vault;
    private readonly AccessTokenStore tokens;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Guid? synced;
    private bool? available;

    public PhoneAlerts(HttpClient http, IPhoneAlertPlatform phone, IRefreshTokenVault vault, AccessTokenStore tokens, TimeProvider clock)
    {
        (this.http, this.phone, this.vault, this.tokens, this.clock) = (http, phone, vault, tokens, clock);
        tokens.Changed += OnSessionChanged;
    }

    /// <summary>Açıldı ya da kapandı.</summary>
    public event Action? Changed;

    /// <summary>Son oturum değişikliğinin arka plandaki işi; testler bekler.</summary>
    public Task Background { get; private set; } = Task.CompletedTask;

    public async Task<PhoneAlertState> StateAsync()
    {
        // Yöneticinin oyuncu profili yok, ona bildirim gitmez.
        if (!tokens.IsSignedIn || tokens.IsAdmin || !phone.IsSupported || !await IsAvailableAsync())
        {
            return PhoneAlertState.Unavailable;
        }

        return !await IsMineAsync() ? PhoneAlertState.Off : phone.IsAllowed ? PhoneAlertState.On : PhoneAlertState.Blocked;
    }

    /// <summary>Kapalı ve son 14 günde "Şimdi değil" denmemiş.</summary>
    public async Task<bool> ShouldOfferAsync() =>
        await StateAsync() == PhoneAlertState.Off
        && !(DateTimeOffset.TryParse(await phone.ReadAsync(LaterName), System.Globalization.CultureInfo.InvariantCulture, out var later) && clock.GetUtcNow() < later);

    public async Task NotNowAsync()
    {
        await phone.WriteAsync(LaterName, (clock.GetUtcNow() + Later).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Changed?.Invoke();
    }

    public async Task<TurnOnOutcome> TurnOnAsync()
    {
        if (tokens.UserId is not { } me)
        {
            return TurnOnOutcome.Failed;
        }

        if (!phone.IsAllowed && !await phone.AskAsync())
        {
            return TurnOnOutcome.Denied;
        }

        if (!await RegisterAsync(me))
        {
            return TurnOnOutcome.Failed;
        }

        await phone.WriteAsync(OwnerName, me.ToString());
        Changed?.Invoke();
        return TurnOnOutcome.On;
    }

    /// <summary>
    /// Sunucuya ulaşılamasa da telefonda kapanır: anahtar ve Firebase adresi silinir, sunucu ilk sinyalde "böyle bir telefon yok" cevabını alıp
    /// kendi kaydını da siler.
    /// </summary>
    public async Task TurnOffAsync()
    {
        var key = await phone.ReadAsync(KeyName);
        await phone.WriteAsync(OwnerName, null);
        await ForgetSessionAsync();
        if (key is not null)
        {
            using var response = await PostAsync("/forget", new { key });
        }

        await phone.ForgetAddressAsync();
        Changed?.Invoke();
    }

    /// <summary>
    /// Uygulama öne geldi: çıkmış bildirimler kalkar (içerik zaten ekranda). Telefon ayarlarından dönülmüş olabilir, ekrandaki ayar yenilenir.
    /// </summary>
    public void Resumed()
    {
        phone.Clear();
        Changed?.Invoke();
        if (synced is null)
        {
            Background = SyncAsync();
        }
    }

    public void OpenSettings() => phone.OpenSettings();

    /// <summary>Firebase adresi değiştirdi ya da izin yeniden verildi: telefon yeniden kaydedilir.</summary>
    public Task ResyncAsync()
    {
        synced = null;
        return Background = SyncAsync();
    }

    /// <summary>Sinyal geldi. Uygulama kapalıyken de çağrılır; hiç fırlatmaz.</summary>
    public async Task ReceiveAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (await phone.ReadAsync(KeyName) is not { } key)
            {
                return;
            }

            var (page, ended) = await ReadAsync(key);
            if (page is null && !ended)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), clock);
                (page, ended) = await ReadAsync(key);
            }

            // Okurken çıkış yapıldıysa anahtar gitmiştir: önceki kişinin bildirimi ekrana düşmesin.
            if (await phone.ReadAsync(KeyName) != key)
            {
                return;
            }

            if (ended)
            {
                await ForgetSessionAsync();
            }
            else if (page is not null)
            {
                await ShowNewAsync(page);
            }
            else if (!phone.IsAppOpen)
            {
                phone.Show(PhoneAlertText.Unread(clock.GetUtcNow()));
            }
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        tokens.Changed -= OnSessionChanged;
        gate.Dispose();
    }

    private async Task ShowNewAsync(PhoneAlertsPage page)
    {
        var shown = Parse(await phone.ReadAsync(ShownName));
        var alerts = page.Notifications.Select(n => (Id: n.Id.ToString(), Alert: PhoneAlertText.Of(n, clock)))
            .Concat(page.Chats.Select(c => (Id: $"{c.MatchId ?? c.FriendId}@{c.At.UtcTicks}", Alert: PhoneAlertText.Of(c))))
            .Where(a => !shown.Contains(a.Id))
            .OrderBy(a => a.Alert.At)
            .ToList();
        await phone.WriteAsync(SinceName, (page.Now - Overlap).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        if (alerts.Count == 0)
        {
            return;
        }

        // Önce yaz, sonra göster: yarıda kesilirse aynı bildirim ikinci kez çalmasın.
        await phone.WriteAsync(ShownName, string.Join(' ', shown.Concat(alerts.Select(a => a.Id)).TakeLast(Remembered)));
        if (phone.IsAppOpen)
        {
            return;
        }

        foreach (var (_, alert) in alerts)
        {
            phone.Show(alert);
        }
    }

    private static List<string> Parse(string? shown) => [.. (shown ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)];

    private void OnSessionChanged()
    {
        if (!tokens.IsSignedIn)
        {
            synced = null;
            phone.Clear();
            Background = ForgetSessionAsync();
        }
        else if (synced != tokens.UserId)
        {
            Background = SyncAsync();
        }
    }

    /// <summary>Her açılışta bir kez: Firebase adresi sessizce değişmiş ya da oturum yenilenmiş olabilir.</summary>
    private async Task SyncAsync()
    {
        if (tokens.UserId is not { } me || !await IsMineAsync() || !phone.IsAllowed)
        {
            return;
        }

        synced = me;
        if (!await RegisterAsync(me))
        {
            synced = null; // bir sonraki oturum yenilemesinde yeniden denenir
        }
    }

    private async Task<bool> RegisterAsync(Guid me)
    {
        if (await phone.AddressAsync() is not { } address)
        {
            return false;
        }

        var known = await phone.ReadAsync(KeyName);
        var key = known ?? Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (await vault.ReadAsync() is not { } refreshToken)
            {
                return false;
            }

            using var response = await PostAsync("", new { refreshToken, address, key });
            if (response?.StatusCode == HttpStatusCode.NoContent)
            {
                if (tokens.UserId != me)
                {
                    return false; // bu arada çıkış yapıldı; sunucudaki kayıt oturumla birlikte bitti
                }

                await StartFromNowAsync(key, isNew: known is null);
                return true;
            }

            // 401: oturum tam bu sırada yenilendi ve okuduğumuz token harcandı. Depoda yenisi var, bir kez daha.
            if (response?.StatusCode != HttpStatusCode.Unauthorized)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Yeni kayıtta geçmiş çalmaz: bildirimi açan kişiye dünün okunmamışları yağmasın.</summary>
    private async Task StartFromNowAsync(string key, bool isNew)
    {
        if (isNew)
        {
            var (page, _) = await ReadAsync(key);
            await phone.WriteAsync(SinceName, (page?.Now ?? clock.GetUtcNow()).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            await phone.WriteAsync(KeyName, key);
        }
    }

    private async Task ForgetSessionAsync()
    {
        foreach (var name in new[] { KeyName, SinceName, ShownName })
        {
            await phone.WriteAsync(name, null);
        }
    }

    private async Task<bool> IsMineAsync() => tokens.UserId is { } me && await phone.ReadAsync(OwnerName) == me.ToString();

    private async Task<bool> IsAvailableAsync()
    {
        if (available is { } known)
        {
            return known;
        }

        try
        {
            available = (await http.GetFromJsonAsync<SignInOptions>("api/auth/options", ApiJson.Options))?.PhoneAlerts == true;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            return false; // bir sonraki sayfada yeniden sorulur
        }

        return available == true;
    }

    private async Task<(PhoneAlertsPage? Page, bool Ended)> ReadAsync(string key)
    {
        using var response = await PostAsync("/alerts", new { key, since = await phone.ReadAsync(SinceName) });
        if (response?.StatusCode != HttpStatusCode.OK)
        {
            return (null, response?.StatusCode == HttpStatusCode.Unauthorized);
        }

        try
        {
            return (await response.Content.ReadFromJsonAsync<PhoneAlertsPage>(ApiJson.Options), false);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            return (null, false);
        }
    }

    private async Task<HttpResponseMessage?> PostAsync(string path, object body)
    {
        try
        {
            return await http.PostAsJsonAsync("api/mobile/phone" + path, body, ApiJson.Options);
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }
}
