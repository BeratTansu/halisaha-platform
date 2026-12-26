using System.Text.Json.Serialization;
using Halisaha.Web.Api;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Web.Session;

public enum ChatChange { Message = 1, Deleted = 2, Read = 3, Delivered = 4 }

/// <summary>"Bu sohbette bir şey değişti" (Dilim 33). Metin taşımaz; ekran sohbeti her zamanki uçtan yeniden okur.</summary>
public sealed record ChatSignal(ChatChange Change, Guid? MatchId, Guid? FriendId, Guid? MessageId)
{
    /// <summary>Hangi sohbet: <see cref="ChatClient.OfMatch"/> ya da <see cref="ChatClient.OfFriend"/>.</summary>
    public string? Thread => MatchId is { } match ? ChatClient.OfMatch(match) : FriendId is { } friend ? ChatClient.OfFriend(friend) : null;
}

/// <summary>Sunucuyla açık duran bağlantı; ekranlar bunu dinler.</summary>
public interface ILiveConnection
{
    /// <summary>Kapalıyken sohbet kendi başına daha sık yenilenir.</summary>
    bool IsOpen { get; }

    event Action<ChatSignal>? ChatChanged;

    /// <summary>Bağlantı (yeniden) kuruldu: kapalıyken gelen sinyaller kaçtı, açık ekran bir kez okusun.</summary>
    event Action? Opened;

    /// <summary>Oturum açıkken çağrılır; zaten çalışıyorsa bir şey yapmaz. Çıkışta kendiliğinden durur.</summary>
    void Start();

    /// <summary>Sayfa yeniden göründü: yeniden denemek için beklenen süre atlanır.</summary>
    void Wake();
}

/// <summary>Bir bağlantının ömrü. Ayrı tutulur ki yeniden bağlanma kuralı gerçek ağ olmadan denenebilsin.</summary>
public interface ILiveTransport
{
    /// <summary>Bağlanır ve kapanana kadar bekler. Hiç kurulamazsa fırlatır.</summary>
    Task RunAsync(string token, Action opened, Action<ChatSignal> received, CancellationToken cancellationToken);
}

/// <summary>
/// Bağlantıyı ayakta tutar (Dilim 33). Token 15 dakikada biter ve sunucu bağlantıyı onunla kapatır; yenisiyle yeniden bağlanılır. Kurulamazsa
/// aralık açılarak denenir. Oturum bittiyse durur. SignalR'ın kendi yeniden bağlanması kullanılmaz: ilk bağlantıyı ve token'ı kapsamıyor.
/// </summary>
public sealed class LiveConnection(ILiveTransport transport, AccessTokenStore tokens, SessionRefresher refresher, TimeProvider clock)
    : ILiveConnection
{
    private static readonly TimeSpan[] Waits =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    /// <summary>Bu kadar yaşayan bağlantı sağlam sayılır, bekleme baştan başlar. Açılıp hemen kapanan (dolu sunucu) sayılmaz.</summary>
    private static readonly TimeSpan Healthy = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan TokenMargin = TimeSpan.FromMinutes(1);

    private CancellationTokenSource? running;
    private CancellationTokenSource? waiting;

    public bool IsOpen { get; private set; }

    public event Action<ChatSignal>? ChatChanged;

    public event Action? Opened;

    public void Start()
    {
        if (running is not null || !tokens.IsSignedIn)
        {
            return;
        }

        running = new CancellationTokenSource();
        tokens.Changed += StopWhenSignedOut;
        _ = RunAsync(running.Token);
    }

    public void Wake() => waiting?.Cancel();

    private void StopWhenSignedOut()
    {
        if (!tokens.IsSignedIn)
        {
            running?.Cancel();
        }
    }

    private async Task RunAsync(CancellationToken stopped)
    {
        var failures = 0;
        while (!stopped.IsCancellationRequested)
        {
            if (tokens.ExpiresWithin(TokenMargin) && await refresher.RefreshAsync() == RefreshOutcome.Rejected)
            {
                break;
            }

            var openedAt = (DateTimeOffset?)null;
            try
            {
                if (tokens.AccessToken is { } token)
                {
                    await transport.RunAsync(token, () =>
                    {
                        (IsOpen, openedAt) = (true, clock.GetUtcNow());
                        Opened?.Invoke();
                    }, signal => ChatChanged?.Invoke(signal), stopped);
                }
            }
            catch (Exception)
            {
                // Ağ yok, sunucu kapalı ya da çıkış yapıldı: aşağıda beklenir ya da biter. Sohbet bu sırada kendi yenilemesiyle çalışır.
            }

            IsOpen = false;
            failures = openedAt is { } since && clock.GetUtcNow() - since >= Healthy ? 0 : failures + 1;
            await WaitAsync(Waits[Math.Clamp(failures - 1, 0, Waits.Length - 1)], stopped);
        }

        tokens.Changed -= StopWhenSignedOut;
        running?.Dispose();
        running = null;
        Start(); // beklerken yeniden giriş yapıldıysa; yapılmadıysa bir şey olmaz
    }

    private async Task WaitAsync(TimeSpan wait, CancellationToken stopped)
    {
        // Bir saniyeye kadar rastgele pay: sunucu yeniden başlayınca herkes aynı anda gelmesin.
        waiting = CancellationTokenSource.CreateLinkedTokenSource(stopped);
        try
        {
            await Task.Delay(wait + TimeSpan.FromMilliseconds(Random.Shared.Next(1000)), clock, waiting.Token);
        }
        catch (OperationCanceledException)
        {
            // Uyandırıldı ya da durduruldu.
        }
        finally
        {
            waiting.Dispose();
            waiting = null;
        }
    }
}

/// <summary>Gerçek bağlantı: yalnızca WebSocket. Tarayıcı başlık koyamadığı için token adreste gider; sunucu onu yalnızca bu adreste kabul eder.</summary>
public sealed class SignalRTransport(NavigationManager navigation) : ILiveTransport
{
    public async Task RunAsync(string token, Action opened, Action<ChatSignal> received, CancellationToken cancellationToken)
    {
        await using var connection = new HubConnectionBuilder()
            .WithUrl(navigation.ToAbsoluteUri("api/live"), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();
        var closed = new TaskCompletionSource();
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
        connection.On("chatChanged", received);

        await connection.StartAsync(cancellationToken);
        opened();
        await closed.Task.WaitAsync(cancellationToken);
    }
}
