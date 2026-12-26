using Halisaha.Web;
using Halisaha.Web.Device;
using Halisaha.Web.Session;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Uygulamayı sunan sunucu API'nin kendisi: CORS yok, refresh çerezi aynı siteye kendiliğinden gider.
builder.Services.AddHalisahaApp(new SiteAddress(new Uri(builder.HostEnvironment.BaseAddress)));
builder.Services.AddSingleton<IRefreshCoordinator, BrowserRefreshCoordinator>();
builder.Services.AddScoped<ILinkSharer, BrowserLinkSharer>();
builder.Services.AddScoped<IDeviceLocation, BrowserLocation>();

var host = builder.Build();

// Oturumu geri yükle: sayfa yenilenince bellek boşalır ama refresh çerezi durur. Çerez yoksa ya da reddedilirse
// ziyaretçi anonim kalır (SessionEnded tetiklenmez); sunucuya ulaşılamazsa da anonim açılır, ilk 401 yeniden dener.
// Bu süre boyunca index.html'deki "Topçu Lazım yükleniyor…" görünür.
await host.Services.GetRequiredService<SessionRefresher>().RefreshAsync();

await host.RunAsync();
