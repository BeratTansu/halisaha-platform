using Android.App;
using Firebase.Messaging;
using Halisaha.Web.Session;

namespace Halisaha.Mobile;

/// <summary>Google'dan gelen boş sinyal burada karşılanır; uygulama kapalıysa Android onu bunun için başlatır.</summary>
[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class AlertService : FirebaseMessagingService
{
    /// <summary>Android sinyali işlemek için 20 saniye verir; sonra süreci durdurabilir.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(19);

    private static PhoneAlerts? Alerts => IPlatformApplication.Current?.Services.GetService<PhoneAlerts>();

    /// <summary>Arka plan iş parçacığında çağrılır ve dönünce iş bitti sayılır: okuma burada beklenir.</summary>
    public override void OnMessageReceived(RemoteMessage message)
    {
        try
        {
            Alerts?.ReceiveAsync().Wait(Limit);
        }
        catch (AggregateException)
        {
            // Bildirim gösterilemedi; zilde duruyor ve bir sonraki sinyalde yeniden okunur. Uygulama bunun için çökmesin.
        }
    }

    public override void OnNewToken(string token) => Alerts?.ResyncAsync();
}
