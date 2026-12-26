using Halisaha.Web.Api;
using Halisaha.Web.Device;
using Halisaha.Web.Session;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Web;

/// <summary>
/// Tarayıcıda ve telefonda aynı olan servisler. Cihaza göre değişenleri (<see cref="IRefreshCoordinator"/>, <see cref="ILinkSharer"/>,
/// <see cref="IDeviceLocation"/>) uygulamayı açan proje verir.
/// </summary>
public static class AppServices
{
    public static IServiceCollection AddHalisahaApp(this IServiceCollection services, SiteAddress site)
    {
        // Oturum (Dilim 12): access token yalnızca bellekte; 401'de bir kez yenile.
        // Saat ve saat dilimi tek yerden (Dilim 13): maç saatleri cihazın saat diliminde gösterilir; testler sabit saat verir.
        services.AddSingleton(site);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AccessTokenStore>();
        services.AddSingleton<SessionRefresher>();
        services.AddScoped<AuthClient>();
        services.AddScoped<LocationClient>();
        services.AddScoped<MeClient>();
        services.AddScoped<MatchClient>();
        services.AddScoped<GuestArea>();
        services.AddScoped<VenueClient>();
        services.AddScoped<StatsClient>();
        services.AddScoped<ChatClient>();
        services.AddScoped<NotificationClient>();
        services.AddScoped<FriendClient>();
        services.AddScoped<SquadClient>();
        services.AddScoped<OpponentClient>();
        services.AddScoped<AdminClient>();
        services.AddScoped<AdminState>();
        services.AddScoped<AvailabilityClient>();
        services.AddScoped<NotificationBadge>();
        // Canlı bağlantı (Dilim 33): uygulama başına bir tane; oturumla başlar, çıkışta durur.
        services.AddScoped<ILiveTransport, SignalRTransport>();
        services.AddScoped<ILiveConnection, LiveConnection>();

        // Her istek AuthorizingHandler'dan geçer.
        services.AddScoped(sp => new HttpClient(new AuthorizingHandler(
            sp.GetRequiredService<AccessTokenStore>(), sp.GetRequiredService<SessionRefresher>()) 
        {
            InnerHandler = new ConnectionHandler(new HttpClientHandler(), ConnectionHandler.DefaultTimeout),
        })
        {
            BaseAddress = site.Base,
        });
        return services;
    }
}
