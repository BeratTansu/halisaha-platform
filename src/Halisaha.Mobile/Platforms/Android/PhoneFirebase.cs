using System.Text.Json;
using Android.Content;
using Android.Gms.Common;
using Android.Gms.Extensions;
using Firebase;
using Firebase.Messaging;

namespace Halisaha.Mobile;

/// <summary>
/// Firebase'e bakan tek yer. Ayarı <c>google-services.json</c>'dan okunur (repoda yok, docs/mobile.md); dosyasız derlenen pakette özellik
/// kapalıdır. Kişi bildirimi açana kadar Google'a hiçbir şey gitmez: manifest'te otomatik başlatma kapalı.
/// </summary>
internal static class PhoneFirebase
{
    public static bool IsReady { get; private set; }

    public static void Start(Context context)
    {
        using var file = typeof(PhoneFirebase).Assembly.GetManifestResourceStream("google-services.json");
        if (file is null || GoogleApiAvailability.Instance.IsGooglePlayServicesAvailable(context) != ConnectionResult.Success)
        {
            return;
        }

        using var json = JsonDocument.Parse(file);
        var project = json.RootElement.GetProperty("project_info");
        var client = json.RootElement.GetProperty("client").EnumerateArray().First(c =>
            c.GetProperty("client_info").GetProperty("android_client_info").GetProperty("package_name").GetString() == context.PackageName);
        FirebaseApp.InitializeApp(context, new FirebaseOptions.Builder()
            .SetProjectId(project.GetProperty("project_id").GetString()!)
            .SetGcmSenderId(project.GetProperty("project_number").GetString()!)
            .SetApplicationId(client.GetProperty("client_info").GetProperty("mobilesdk_app_id").GetString()!)
            .SetApiKey(client.GetProperty("api_key")[0].GetProperty("current_key").GetString()!)
            .Build());
        IsReady = true;
    }

    public static async Task<string?> AddressAsync()
    {
        try
        {
            return IsReady ? (await FirebaseMessaging.Instance.GetToken().AsAsync<Java.Lang.String>())?.ToString() : null;
        }
        catch (Java.Lang.Exception)
        {
            return null; // internet yok ya da Google hizmetleri cevap vermedi
        }
    }

    public static async Task ForgetAsync()
    {
        try
        {
            if (IsReady)
            {
                await FirebaseMessaging.Instance.DeleteToken().AsAsync();
            }
        }
        catch (Java.Lang.Exception)
        {
            // İnternet yok: adres Google'da kalır ama bizim sunucumuz artık ona bir şey göndermez.
        }
    }
}
