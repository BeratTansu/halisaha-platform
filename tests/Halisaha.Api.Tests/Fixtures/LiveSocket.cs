using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Halisaha.Api.Live;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Tarayıcının açtığı bağlantının aynısı (Dilim 33): token adreste, SignalR'ın JSON iletisi elle okunur. SignalR istemcisi kullanılmaz: o,
/// tarayıcı dışında token'ı başlığa yazar ve asıl yolu denemezdi.
/// </summary>
public sealed class LiveSocket : IAsyncDisposable
{
    private const char End = '\u001e';
    private readonly WebSocket _socket;
    private readonly List<string> _signals = [];
    private readonly SemaphoreSlim _arrived = new(0);
    private readonly Task _reading;
    private int _next;

    private LiveSocket(WebSocket socket)
    {
        _socket = socket;
        _reading = ReadAsync();
    }

    /// <summary>Sunucu bağlantıyı kapatınca biter.</summary>
    public Task Closed => _reading;

    public static async Task<LiveSocket> ConnectAsync(WebApplicationFactory<Program> factory, string? token, string path = LiveHub.Path)
    {
        var query = token is null ? "" : $"?access_token={Uri.EscapeDataString(token)}";
        var socket = await factory.Server.CreateWebSocketClient().ConnectAsync(new Uri($"ws://localhost{path}{query}"), CancellationToken.None);
        await socket.SendAsync(Encoding.UTF8.GetBytes($$"""{"protocol":"json","version":1}{{End}}"""), WebSocketMessageType.Text, true, CancellationToken.None);
        var live = new LiveSocket(socket);
        await live._arrived.WaitAsync(TimeSpan.FromSeconds(10)); // el sıkışmanın cevabı: bundan sonra gönderilen sinyal kaçmaz
        return live;
    }

    /// <summary>Sıradaki sinyal; 10 saniyede gelmezse test düşer.</summary>
    public async Task<JsonElement> NextAsync()
    {
        Assert.True(await _arrived.WaitAsync(TimeSpan.FromSeconds(10)), "No signal arrived.");
        lock (_signals)
        {
            using var json = JsonDocument.Parse(_signals[_next++]);
            Assert.Equal(LiveHub.ChatChanged, json.RootElement.GetProperty("target").GetString());
            return json.RootElement.GetProperty("arguments")[0].Clone();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _socket.Abort();
        await _reading;
        _socket.Dispose();
        _arrived.Dispose();
    }

    private async Task ReadAsync()
    {
        var buffer = new byte[4096];
        var text = new StringBuilder();
        var shaken = false;
        try
        {
            while (_socket.State == WebSocketState.Open)
            {
                var part = await _socket.ReceiveAsync(buffer, CancellationToken.None);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                text.Append(Encoding.UTF8.GetString(buffer, 0, part.Count));
                int end;
                while ((end = text.ToString().IndexOf(End, StringComparison.Ordinal)) >= 0)
                {
                    var record = text.ToString(0, end);
                    text.Remove(0, end + 1);
                    if (!shaken)
                    {
                        shaken = true;
                        _arrived.Release();
                    }
                    else if (record.Contains("\"type\":1", StringComparison.Ordinal)) // 6: canlılık iletisi
                    {
                        lock (_signals)
                        {
                            _signals.Add(record);
                        }

                        _arrived.Release();
                    }
                }
            }
        }
        catch (Exception exception) when (exception is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            // Kapandı.
        }
    }
}
