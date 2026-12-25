using Halisaha.Web;
using Halisaha.Web.Api;
using Halisaha.Web.Matches;
using Halisaha.Web.Session;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Oturum (Dilim 12): access token yalnızca bellekte; 401'de bir kez yenile; yenileme sekmeler arası kilitle.
// Saat ve saat dilimi tek yerden (Dilim 13): maç saatleri tarayıcının saat diliminde gösterilir; testler sabit saat verir.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AccessTokenStore>();
builder.Services.AddSingleton<IRefreshCoordinator, BrowserRefreshCoordinator>();
builder.Services.AddSingleton<SessionRefresher>();
builder.Services.AddScoped<AuthClient>();
builder.Services.AddScoped<LocationClient>();
builder.Services.AddScoped<MeClient>();
builder.Services.AddScoped<MatchClient>();
builder.Services.AddScoped<VenueClient>();
builder.Services.AddScoped<StatsClient>();
builder.Services.AddScoped<ChatClient>();
builder.Services.AddScoped<NotificationClient>();
builder.Services.AddScoped<FriendClient>();
builder.Services.AddScoped<SquadClient>();
builder.Services.AddScoped<OpponentClient>();
builder.Services.AddScoped<AdminClient>();
builder.Services.AddScoped<AdminState>();
builder.Services.AddScoped<AvailabilityClient>();
builder.Services.AddScoped<NotificationBadge>();
// Canlı bağlantı (Dilim 33): uygulama başına bir tane; oturumla başlar, çıkışta durur.
builder.Services.AddScoped<ILiveTransport, SignalRTransport>();
builder.Services.AddScoped<ILiveConnection, LiveConnection>();
builder.Services.AddScoped<DeviceLocation>();

// API aynı adreste: uygulamayı sunan sunucu API'nin kendisi. CORS yok, refresh çerezi aynı siteye kendiliğinden gider.
// Her istek AuthorizingHandler'dan geçer.
builder.Services.AddScoped(sp => new HttpClient(new AuthorizingHandler(
    sp.GetRequiredService<AccessTokenStore>(), sp.GetRequiredService<SessionRefresher>()) { InnerHandler = new HttpClientHandler() })
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
});

var host = builder.Build();

// Oturumu geri yükle: sayfa yenilenince bellek boşalır ama refresh çerezi durur. Çerez yoksa ya da reddedilirse
// ziyaretçi anonim kalır (SessionEnded tetiklenmez); sunucuya ulaşılamazsa da anonim açılır, ilk 401 yeniden dener.
// Bu süre boyunca index.html'deki "Topçu Lazım yükleniyor…" görünür.
await host.Services.GetRequiredService<SessionRefresher>().RefreshAsync();

await host.RunAsync();
