using Halisaha.Web;
using Halisaha.Web.Session;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Oturum (Dilim 12): access token yalnızca bellekte; 401'de bir kez yenile; yenileme sekmeler arası kilitle.
builder.Services.AddSingleton<AccessTokenStore>();
builder.Services.AddSingleton<IRefreshCoordinator, BrowserRefreshCoordinator>();
builder.Services.AddSingleton<SessionRefresher>();

// API aynı adreste: uygulamayı sunan sunucu API'nin kendisi. CORS yok, refresh çerezi aynı siteye kendiliğinden gider.
// Her istek AuthorizingHandler'dan geçer.
builder.Services.AddScoped(sp => new HttpClient(new AuthorizingHandler(
    sp.GetRequiredService<AccessTokenStore>(), sp.GetRequiredService<SessionRefresher>()) { InnerHandler = new HttpClientHandler() })
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
});

await builder.Build().RunAsync();
