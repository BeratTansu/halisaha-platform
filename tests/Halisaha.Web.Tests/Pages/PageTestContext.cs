using Bunit;
using Halisaha.Web.Api;
using Halisaha.Web.Device;
using Halisaha.Web.Matches;
using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Web.Tests.Pages;

/// <summary>
/// Sayfaları gerçek servislerle, sahte API'yle çizen ortam (bUnit). Uygulamadaki gibi tek HttpClient: istekler
/// AuthorizingHandler'dan geçip <see cref="Api"/>'ye gider.
/// </summary>
public abstract class PageTestContext : BunitContext
{
    protected const string TokenJson = """{"userId":"3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e","accessToken":"new-token","expiresIn":900}""";

    protected PageTestContext()
    {
        Services.AddSingleton<TimeProvider>(Clock);
        Services.AddSingleton(Tokens);
        Services.AddSingleton<IRefreshCoordinator>(Coordinator);
        Services.AddSingleton<SessionRefresher>();
        Services.AddScoped(sp => new HttpClient(
            new AuthorizingHandler(Tokens, sp.GetRequiredService<SessionRefresher>()) { InnerHandler = Api })
        {
            BaseAddress = new Uri("https://halisaha.test/"),
        });
        Services.AddScoped<AuthClient>();
        Services.AddScoped<LocationClient>();
        Services.AddScoped<MeClient>();
        Services.AddScoped<MatchClient>();
        Services.AddScoped<GuestArea>();
        Services.AddScoped<VenueClient>();
        Services.AddScoped<StatsClient>();
        Services.AddScoped<ChatClient>();
        Services.AddScoped<NotificationClient>();
        Services.AddScoped<FriendClient>();
        Services.AddScoped<SquadClient>();
        Services.AddScoped<OpponentClient>();
        Services.AddScoped<AdminClient>();
        Services.AddScoped<AdminState>();
        Services.AddScoped<AvailabilityClient>();
        Services.AddScoped<NotificationBadge>();
        Services.AddSingleton<ILiveConnection>(Live);
        Services.AddScoped<IDeviceLocation, BrowserLocation>();
        Services.AddScoped<ILinkSharer, BrowserLinkSharer>();
        // Bilerek bUnit'in adresinden (http://localhost) farklı: paylaşılan bağlantı sitenin adresini taşımalı.
        Services.AddSingleton(new SiteAddress(new Uri("https://halisaha.test/")));
    }

    protected FakeApi Api { get; } = new();

    /// <summary>Cuma 4 Aralık 2026, 15:00 İstanbul (12:00 UTC).</summary>
    protected FixedClock Clock { get; } = new(new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero));

    protected AccessTokenStore Tokens { get; } = new();

    protected FakeCoordinator Coordinator { get; } = new();

    /// <summary>Dilim 33: canlı bağlantı; sinyali test çalar.</summary>
    protected FakeLiveConnection Live { get; } = new();

    protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    /// <summary>Gidilen son adres, sitenin köküne göre (ör. "/matches/7").</summary>
    protected string CurrentPath => "/" + Navigation.ToBaseRelativePath(Navigation.Uri);

    /// <summary>Sayfayı tarayıcıdaki gibi açar: önce adrese gidilir, sorgu parametreleri ([SupplyParameterFromQuery]) oradan okunur.</summary>
    protected IRenderedComponent<TPage> Open<TPage>(string url)
        where TPage : IComponent
    {
        Navigation.NavigateTo(url);
        return Render<TPage>();
    }

    protected void SignIn() => Tokens.Set(new AuthResponse(Guid.NewGuid(), "current-token", 900));

    /// <summary>Dilim 26 Parti 2: "role": ["Admin"] taşıyan (imzası sahte) bir token; arayüz yalnızca rolü okur.</summary>
    protected static string AdminToken =>
        "eyJhbGciOiJIUzI1NiJ9." + Convert.ToBase64String("""{"sub":"a","role":["Admin"]}"""u8.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".sig";

    protected void SignInAsAdmin() => Tokens.Set(new AuthResponse(Guid.NewGuid(), AdminToken, 900));
}
