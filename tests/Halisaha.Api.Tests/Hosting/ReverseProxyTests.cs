using System.Net;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.Tests.Hosting;

/// <summary>
/// Proxy başlıkları (Dilim 28) gerçek pipeline'da. Bağlantının geldiği adres test başlığıyla (TestClientIp), istemcinin iddia ettiği adres
/// X-Forwarded-For ile verilir. Veritabanı gerekmez: istekler bilerek geçersiz (400), limit 3.
/// </summary>
public sealed class ReverseProxyTests
{
    private const int Limit = 3;
    private const string Login = "/api/auth/login";
    private const string Proxy = "172.30.0.2";
    private const string Ahmet = "203.0.113.10";
    private const string Mert = "198.51.100.7";

    private static WebApplicationFactory<Program> Create(string? network = "172.30.0.0/24") =>
        TestApp.Create(TestApp.UnusedConnectionString, builder =>
        {
            builder.UseSetting("RateLimiting:Auth:PermitLimit", "3");
            builder.UseSetting("https_port", "443");
            if (network is not null)
            {
                builder.UseSetting("ReverseProxy:KnownNetworks:0", network);
            }

            TestClientIp.AddTo(builder);
        });

    private static async Task<HttpStatusCode> LoginAsync(HttpClient client, string connection, string? forwardedFor)
    {
        using var request = TestClientIp.Post(Login, new { }, connection);
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }

        request.Headers.Add("X-Forwarded-Proto", "https");
        return (await client.SendAsync(request)).StatusCode;
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory, string scheme = "https") =>
        factory.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri($"{scheme}://halisaha.test") });

    [Fact]
    public async Task BehindTheProxy_EachClientHasItsOwnQuota()
    {
        using var factory = Create();
        using var client = Client(factory);
        for (var i = 0; i < Limit; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, await LoginAsync(client, Proxy, Ahmet));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, Proxy, Ahmet));
        Assert.Equal(HttpStatusCode.BadRequest, await LoginAsync(client, Proxy, Mert)); // Ahmet'in kotası Mert'i etkilemez
    }

    [Theory]
    [InlineData("172.30.0.0/24")] // proxy var ama bağlantı ondan gelmiyor
    [InlineData(null)]            // ayar yok (geliştirme)
    public async Task AStranger_CannotChooseHisQuota_WithAFakeHeader(string? network)
    {
        using var factory = Create(network);
        using var client = Client(factory);
        for (var i = 0; i < Limit; i++)
        {
            await LoginAsync(client, Ahmet, $"192.0.2.{i}");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, Ahmet, "192.0.2.99"));
    }

    [Fact]
    public async Task ThroughTheProxy_OnlyTheAddressTheProxyAdded_Counts()
    {
        // Saldırgan başlığı kendisi doldurur, proxy sona gerçek adresi ekler: "uydurma, gerçek".
        using var factory = Create();
        using var client = Client(factory);
        for (var i = 0; i < Limit; i++)
        {
            await LoginAsync(client, Proxy, $"192.0.2.{i}, {Ahmet}");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, Proxy, $"192.0.2.99, {Ahmet}"));
        Assert.Equal(HttpStatusCode.BadRequest, await LoginAsync(client, Proxy, $"192.0.2.99, {Mert}"));
    }

    [Fact]
    public async Task AnInnerAddressAtTheEnd_StopsTheReading() // Docker bazı bağlantıları kendi ağ geçidi adresiyle gösterir
    {
        using var factory = Create();
        using var client = Client(factory);
        for (var i = 0; i < Limit; i++)
        {
            await LoginAsync(client, Proxy, $"192.0.2.{i}, 172.30.0.1");
        }

        // Son halka bilinen ağdan olsa da bir öncekine (saldırganın yazdığına) geçilmez.
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, Proxy, "192.0.2.99, 172.30.0.1"));
    }

    [Theory]
    [InlineData(Proxy, HttpStatusCode.Unauthorized)]        // Caddy https'i sonlandırdı: yönlendirme döngüsü yok
    [InlineData(Ahmet, HttpStatusCode.TemporaryRedirect)]   // yabancının "ben https'im" demesi sayılmaz
    public async Task TheSchemeIsTakenFromTheProxyOnly(string connection, HttpStatusCode expected)
    {
        using var factory = Create();
        using var client = Client(factory, "http");
        using var request = TestClientIp.Get("/api/me", connection);
        request.Headers.Add("X-Forwarded-Proto", "https");

        Assert.Equal(expected, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")] // varsayılan: çerçeve 127.0.0.1'e güvenir, o da listeden çıkar
    public void OnlyOurNetworkIsTrusted_WhateverTheFrameworksSwitchSays(string trustEveryone)
    {
        // ASPNETCORE_FORWARDEDHEADERS_ENABLED=true bilinen ağları boşaltır, yani herkese güvenir. Bizim listemiz son sözü söyler.
        // Ayarın kendisine bakılır: çerçevenin eklediği ara katman TestClientIp'ten önce çalışır, istekle ölçülemez.
        using var factory = Create().WithWebHostBuilder(builder => builder.UseSetting("ForwardedHeaders_Enabled", trustEveryone));

        var headers = factory.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Equal([System.Net.IPNetwork.Parse("172.30.0.0/24")], headers.KnownIPNetworks);
        Assert.Empty(headers.KnownProxies);
        Assert.Equal(1, headers.ForwardLimit);
    }
}
