using Android.App;
using Android.Content;
using Android.Provider;
using AndroidX.Core.App;
using Halisaha.Web;
using Halisaha.Web.Device;

namespace Halisaha.Mobile;

/// <summary>Bildirimin Android tarafı: izin, kanallar, ekrana çıkarma ve şifreli depo.</summary>
public sealed class PhoneAlertPlatform(SiteAddress site) : IPhoneAlertPlatform
{
    /// <summary>Bütün bildirimler aynı numarada; birbirinden etiketle ayrılır.</summary>
    private const int Id = 1;

    private static readonly int Turf = Android.Graphics.Color.ParseColor("#0B6B37").ToArgb();

    private static Context Context => Android.App.Application.Context;

    private static NotificationManagerCompat Manager => NotificationManagerCompat.From(Context)!;

    /// <summary>
    /// Kişinin telefon ayarlarında ayrı ayrı kapatabildiği türler. Android adı ve önemi ilk kurulumda alır; sonra önem kişinindir, kod
    /// değiştiremez. Id değişirse kişinin seçimi kaybolur.
    /// </summary>
    public static void CreateChannels(Context context)
    {
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        foreach (var (channel, name, about, importance) in new[]
        {
            (PhoneAlertChannel.Messages, "Mesajlar", "Arkadaşından gelen birebir mesaj", NotificationImportance.High),
            (PhoneAlertChannel.RosterChat, "Kadro sohbeti", "Maç kadrosunun sohbeti", NotificationImportance.Default),
            (PhoneAlertChannel.Matches, "Maçlar", "Davet, başvuru, kadro, iptal ve maç hatırlatması", NotificationImportance.Default),
            (PhoneAlertChannel.Teams, "Takımlar ve rakipler", "Takım daveti, maç teklifi ve skor onayı", NotificationImportance.Default),
            (PhoneAlertChannel.Friends, "Arkadaşlık", "Arkadaşlık isteği ve kabulü", NotificationImportance.Default),
        })
        {
            manager.CreateNotificationChannel(new NotificationChannel(IdOf(channel), name, importance) { Description = about });
        }
    }

    public bool IsSupported => PhoneFirebase.IsReady;

    public bool IsAllowed => Manager.AreNotificationsEnabled();

    public bool IsAppOpen => MainActivity.IsOpen;

    public Task<bool> AskAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        await Permissions.RequestAsync<Permissions.PostNotifications>();
        return IsAllowed;
    });

    public Task<string?> AddressAsync() => PhoneFirebase.AddressAsync();

    public Task ForgetAddressAsync() => PhoneFirebase.ForgetAsync();

    public void OpenSettings() => Context.StartActivity(new Intent(Settings.ActionAppNotificationSettings)
        .PutExtra(Settings.ExtraAppPackage, Context.PackageName).AddFlags(ActivityFlags.NewTask));

    public async Task<string?> ReadAsync(string name)
    {
        try
        {
            return await SecureStorage.Default.GetAsync(name);
        }
        catch (Exception)
        {
            SecureStorage.Default.Remove(name); // SecureVault ile aynı: çözülemeyen kayıt yok sayılır
            return null;
        }
    }

    public Task WriteAsync(string name, string? value)
    {
        if (value is not null)
        {
            return SecureStorage.Default.SetAsync(name, value);
        }

        SecureStorage.Default.Remove(name);
        return Task.CompletedTask;
    }

    public void Show(PhoneAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (!IsAllowed)
        {
            return;
        }

        // Bağlantıya dokunmakla aynı yol: MainActivity onu AppLinks'e verir.
        var open = new Intent(Intent.ActionView, Android.Net.Uri.Parse(site.Of(alert.Page))!, Context, typeof(MainActivity));
        var tap = PendingIntent.GetActivity(Context, 0, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
        var notification = Draft(alert.Channel)
            .SetContentTitle(alert.Title)!
            .SetContentText(alert.Text)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(alert.Text))!
            .SetWhen(alert.At.ToUnixTimeMilliseconds())!
            .SetShowWhen(true)!
            .SetContentIntent(tap)!
            .SetAutoCancel(true)!
            // Kadroda peş peşe yazılınca satır yenilenir ama telefon bir kez öter; birebir mesaj her seferinde.
            .SetOnlyAlertOnce(alert.Channel != PhoneAlertChannel.Messages)!
            // Kilit ekranında ad ve metin, kişinin telefon ayarına göre görünür; gizliyse yalnızca aşağıdaki.
            .SetVisibility(NotificationCompat.VisibilityPrivate)!
            .SetPublicVersion(Draft(alert.Channel).SetContentTitle(Brand.Name)!.SetContentText("Yeni bir bildirimin var")!.Build())!
            .Build()!;
        Manager.Notify(alert.Tag, Id, notification);
    }

    public void Clear() => Manager.CancelAll();

    private static NotificationCompat.Builder Draft(PhoneAlertChannel channel) =>
        new NotificationCompat.Builder(Context, IdOf(channel)).SetSmallIcon(Resource.Drawable.ic_alert)!.SetColor(Turf)!;

    private static string IdOf(PhoneAlertChannel channel) => channel switch
    {
        PhoneAlertChannel.Messages => "messages",
        PhoneAlertChannel.RosterChat => "roster-chat",
        PhoneAlertChannel.Teams => "teams",
        PhoneAlertChannel.Friends => "friends",
        _ => "matches",
    };
}
