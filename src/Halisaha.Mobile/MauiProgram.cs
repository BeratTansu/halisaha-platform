using System.Reflection;
using Halisaha.Web;
using Halisaha.Web.Device;
using Halisaha.Web.Session;
using Microsoft.Extensions.Logging;

namespace Halisaha.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<MobileApp>();
        builder.Services.AddMauiBlazorWebView();

        var site = new SiteAddress(new Uri(typeof(MauiProgram).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "SiteAddress").Value!));
        builder.Services.AddHalisahaApp(site);
        builder.Services.AddSingleton<IRefreshTokenVault, SecureVault>();
        builder.Services.AddSingleton<IRefreshCoordinator>(sp =>
            new DeviceRefreshCoordinator(DeviceRefreshCoordinator.CreateHttp(site), sp.GetRequiredService<IRefreshTokenVault>()));
        builder.Services.AddSingleton<ILinkSharer, PhoneLinkSharer>();
        builder.Services.AddSingleton<IDeviceLocation, PhoneLocation>();
        builder.Services.AddSingleton<AppLinks>();
        builder.Services.AddSingleton<IPhoneAlertPlatform, PhoneAlertPlatform>();
        // 8 saniye: Android'in bir sinyale verdiği 20 saniyeye iki deneme sığsın.
        builder.Services.AddSingleton(sp => new PhoneAlerts(
            DeviceRefreshCoordinator.CreateHttp(site, TimeSpan.FromSeconds(8)), sp.GetRequiredService<IPhoneAlertPlatform>(),
            sp.GetRequiredService<IRefreshTokenVault>(), sp.GetRequiredService<AccessTokenStore>(), sp.GetRequiredService<TimeProvider>()));

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
