using Halisaha.Web;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebView.Maui;

namespace Halisaha.Mobile;

public sealed class MobileApp : Application
{
    protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage()) { Title = Brand.Name };
}

/// <summary>Tek sayfa: içinde sitenin ekranları (Halisaha.Ui) çalışan bir görünüm.</summary>
public sealed class MainPage : ContentPage
{
    private static readonly Color Turf = Color.FromArgb("#0B6B37");

    private readonly BlazorWebView web = new() { HostPage = "wwwroot/index.html", BackgroundColor = Turf };

    public MainPage()
    {
        // Saatin ve gezinme çubuğunun arkası çim yeşili; içerik ikisinin arasında, klavye açılınca onun üstünde kalır.
        BackgroundColor = Turf;
        SafeAreaEdges = SafeAreaEdges.All;
        web.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(MobileRoot) });
        web.RootComponents.Add(new RootComponent { Selector = "head::after", ComponentType = typeof(HeadOutlet) });
        Content = web;
    }

    /// <summary>Telefonun geri tuşu önce sayfalar arasında geri gider, ilk sayfadaysa uygulamadan çıkar.</summary>
    protected override bool OnBackButtonPressed()
    {
        if (web.Handler?.PlatformView is Android.Webkit.WebView view && view.CanGoBack())
        {
            view.GoBack();
            return true;
        }

        return base.OnBackButtonPressed();
    }
}
