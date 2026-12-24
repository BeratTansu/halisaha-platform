using System.Text.Json.Serialization;
using Halisaha.Application.Abstractions.Chat;
using Halisaha.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;

namespace Halisaha.Api.Live;

/// <summary>
/// Canlı bağlantı (Dilim 33). Sunucudan istemciye tek yönlü: istemcinin çağırabileceği bir metot yok, yazma ve okuma her zamanki uçlardan.
/// Bu yüzden kural da yok; kime sinyal gideceğini <c>ChatAnnouncer</c> her seferinde veritabanından sorar.
/// </summary>
[Authorize]
public sealed class LiveHub : Hub
{
    public const string Path = "/api/live";

    /// <summary>İstemcinin dinlediği olayın adı.</summary>
    public const string ChatChanged = "chatChanged";
}

/// <summary>Bir kişinin bütün sekmeleri ve cihazları token'daki <c>sub</c> ile bulunur (claim adları çevrilmiyor, SignalR'ın varsayılanı onu bulamaz).</summary>
internal sealed class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User.FindFirst(JwtTokenValidation.SubjectClaimType)?.Value;
}

/// <summary>Tek sunucu: açık bağlantılar bu sürecin belleğinde. İkinci bir API sunucusu eklenirse ortak kanal (Redis) gerekir.</summary>
internal sealed class SignalRChatSignals(IHubContext<LiveHub> hub) : IChatSignals
{
    public Task SendAsync(IReadOnlyCollection<Guid> recipients, ChatSignal signal) =>
        hub.Clients.Users([.. recipients.Select(id => id.ToString())]).SendAsync(LiveHub.ChatChanged, signal);
}

internal static class LiveConnection
{
    /// <summary>Bütün uygulamada aynı anda açık bağlantı. Dolunca yenisi açılmaz, o ekranlar eskisi gibi birkaç saniyede bir yenilenir.</summary>
    public const int MaxConnections = 2000;

    public static void AddLiveConnection(this WebApplicationBuilder builder)
    {
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxConcurrentUpgradedConnections = MaxConnections);
        builder.Services.AddSignalR(options => options.MaximumReceiveMessageSize = 1024) // istemciden yalnızca el sıkışma ve "buradayım" gelir
            .AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
        builder.Services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();
        builder.Services.AddSingleton<IChatSignals, SignalRChatSignals>();
    }

    public static void MapLiveConnection(this WebApplication app) =>
        app.MapHub<LiveHub>(LiveHub.Path, options =>
        {
            // Yedek yol SignalR'ın uzun yoklaması değil, sohbetin kendi yenilemesi: tek taşıma, tek davranış.
            options.Transports = HttpTransportType.WebSockets;
            // Token 15 dakikalık; bağlantı ondan uzun yaşamaz. İstemci yeni token'la yeniden bağlanır, oturumu kapanan bağlanamaz.
            options.CloseOnAuthenticationExpiration = true;
        });
}
