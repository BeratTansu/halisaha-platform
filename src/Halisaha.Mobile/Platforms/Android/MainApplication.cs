using Android.App;
using Android.Runtime;

namespace Halisaha.Mobile;

[Application]
public sealed class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    /// <summary>Uygulama kapalıyken gelen sinyalde de çalışır; ekran açılmaz.</summary>
    public override void OnCreate()
    {
        PhoneAlertPlatform.CreateChannels(this);
        PhoneFirebase.Start(this);
        base.OnCreate();
    }
}
