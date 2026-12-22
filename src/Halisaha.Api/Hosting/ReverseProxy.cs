using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace Halisaha.Api.Hosting;

/// <summary>Uygulamanın önündeki ters proxy (Dilim 28). Gizli değil; canlıda <c>ReverseProxy__KnownNetworks__0</c>.</summary>
public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    /// <summary>
    /// <c>X-Forwarded-For</c> ve <c>X-Forwarded-Proto</c> başlıklarına yalnızca bu ağlardan gelen bağlantıda güvenilir (CIDR, ör.
    /// compose ağı <c>172.30.0.0/24</c>). Boşsa başlıklar hiç okunmaz (geliştirme: proxy yok).
    /// </summary>
    public string[] KnownNetworks { get; set; } = [];
}

/// <summary>
/// Proxy arkasında bağlantının sahibi proxy'dir: başlık okunmazsa bütün kullanıcılar tek hız sınırı kovasına düşer (22 Aralık'ta
/// ölçüldü: 24 farklı adresle 21. istek 429). Başlığa herkesten güvenilirse tersi olur: saldırgan her istekte başka bir adres yazıp
/// sınırı hiç görmez. Bu yüzden başlık yalnızca bilinen ağdan ve yalnızca son halkadan (proxy'nin kendi yazdığı) okunur.
/// </summary>
internal static class ReverseProxy
{
    // /8, özel ağların en genişi (10.0.0.0/8). Daha genişi, yani 0.0.0.0/0, "herkese güven" demektir.
    private const int WidestPrefix = 8;

    public static IServiceCollection AddReverseProxy(this IServiceCollection services, bool required)
    {
        // Canlıda ayar zorunlu: unutulursa uygulama çalışır görünür, birkaç yanlış giriş herkesi kilitler.
        services.AddOptions<ReverseProxyOptions>()
            .BindConfiguration(ReverseProxyOptions.SectionName)
            .Validate(o => !required || o.KnownNetworks.Length > 0,
                $"{ReverseProxyOptions.SectionName}:KnownNetworks is required in Production (the network of the reverse proxy, e.g. 172.30.0.0/24).")
            .Validate(o => o.KnownNetworks.All(n => IPNetwork.TryParse(n, out var network) && network.PrefixLength >= WidestPrefix),
                $"{ReverseProxyOptions.SectionName}:KnownNetworks must contain networks in CIDR form, /{WidestPrefix} or narrower (e.g. 172.30.0.0/24).")
            .ValidateOnStart();

        // PostConfigure: ASPNETCORE_FORWARDEDHEADERS_ENABLED=true listeleri boşaltıp herkese güvenir; son söz burada.
        services.AddOptions<ForwardedHeadersOptions>().PostConfigure<IOptions<ReverseProxyOptions>>((headers, proxy) =>
        {
            if (proxy.Value.KnownNetworks.Length == 0)
            {
                return;
            }

            // Host alınmaz: maildeki bağlantının kökü zaten ayardan geliyor, başka kullanan yok.
            headers.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            headers.ForwardLimit = 1;
            headers.KnownProxies.Clear(); // varsayılanda loopback var
            headers.KnownIPNetworks.Clear();
            foreach (var network in proxy.Value.KnownNetworks)
            {
                headers.KnownIPNetworks.Add(IPNetwork.Parse(network));
            }
        });

        return services;
    }

    /// <summary>Hattın en başında: hız sınırı gerçek adresi, https yönlendirmesi gerçek şemayı görmeli.</summary>
    public static void UseReverseProxy(this WebApplication app)
    {
        // Doğrulanmış ayar değil ham değer: eksik ayar burada tek başına patlamasın, açılıştaki doğrulama bütün eksikleri birlikte söylesin.
        if (app.Configuration.GetSection($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.KnownNetworks)}").GetChildren().Any())
        {
            app.UseForwardedHeaders();
        }
    }
}
