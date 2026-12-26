using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Halisaha.Web.Device;

namespace Halisaha.Mobile;

/// <summary>Paylaşılan bağlantılar (maç, takım, arkadaş, teklif) burada açılır. Doğrulaması sitedeki assetlinks.json'da.</summary>
[Activity(
    Theme = "@style/Maui.SplashTheme", MainLauncher = true, Exported = true, LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(
    [Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], AutoVerify = true,
    DataScheme = "https", DataHost = "topculazim.com.tr", DataPathPrefixes = ["/matches/", "/t/", "/f/", "/o/"])]
public sealed class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null) // ekran yeniden kurulunca aynı bağlantı ikinci kez açılmasın
        {
            OpenLink(Intent);
        }
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenLink(intent);
    }

    private static void OpenLink(Intent? intent)
    {
        if (intent?.Action == Intent.ActionView)
        {
            IPlatformApplication.Current?.Services.GetRequiredService<AppLinks>().Open(intent.DataString);
        }
    }
}
