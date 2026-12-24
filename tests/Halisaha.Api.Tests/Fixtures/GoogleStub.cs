using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Google'ın yerine geçen sunucu tarafı (Dilim 37): kod değişimi ve kullanıcı bilgisi. Gerisi gerçek: state, PKCE, tek kullanımlık çerez,
/// ASP.NET'in Google handler'ı ve bizim dönüş kodumuz. Tarayıcıyı <see cref="Browser"/> oynar: https, çerez saklar, yönlendirmeyi izlemez.
/// </summary>
public sealed class GoogleStub : HttpMessageHandler
{
    public const string ClientSecret = "stub-secret";

    public object Person { get; set; } = new { };

    public string? LastTokenRequest { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        object body;
        if (request.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal))
        {
            LastTokenRequest = await request.Content!.ReadAsStringAsync(cancellationToken);
            body = new { access_token = "stub", token_type = "Bearer", expires_in = 3600 };
        }
        else
        {
            body = Person;
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
    }

    public static object Someone(string email, string subject, bool verified = true, string? domain = null) =>
        new { sub = subject, email, email_verified = verified, given_name = "Ayşe", family_name = "Kaya", hd = domain };

    public WebApplicationFactory<Program> CreateFactory(ApiFixture fixture, Action<IWebHostBuilder>? configure = null) => fixture.CreateFactory(builder =>
    {
        builder.UseSetting("Google:ClientId", "stub-client");
        builder.UseSetting("Google:ClientSecret", ClientSecret);
        builder.ConfigureTestServices(services =>
            services.Configure<GoogleOptions>(GoogleDefaults.AuthenticationScheme, o => o.Backchannel = new HttpClient(this, disposeHandler: false)));
        configure?.Invoke(builder);
    });

    public static HttpClient Browser(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = true,
    });

    /// <summary>"Google ile devam et"e basar, Google'da hesabını seçer, döner. Dönüş cevabı (yönlendirme) verilir.</summary>
    public static async Task<HttpResponseMessage> ContinueAsync(HttpClient browser, string returnUrl = "/")
    {
        var start = await browser.GetAsync("/api/auth/google/start?returnUrl=" + Uri.EscapeDataString(returnUrl));
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var query = System.Web.HttpUtility.ParseQueryString(start.Headers.Location!.Query);
        Assert.Equal("https://localhost/api/auth/google/callback", query["redirect_uri"]);
        return await browser.GetAsync($"/api/auth/google/callback?code=stub&state={Uri.EscapeDataString(query["state"]!)}");
    }
}
