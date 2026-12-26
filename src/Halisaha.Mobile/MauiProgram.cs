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

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
