using System.Security.Cryptography;
using Halisaha.Infrastructure.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Testlerin uygulama host'u: ortam "Testing" (appsettings.Development.json ve user-secrets yüklenmez),
/// bağlantı ve JWT anahtarı yalnızca buradan gelir. Veritabanı gerektirmeyen testler (ör. açılış doğrulaması,
/// token doğrulama ayarı) kullanılmayan bir bağlantı ile doğrudan bunu çağırır; uygulama açılırken DB'ye bağlanmaz.
/// </summary>
public static class TestApp
{
    /// <summary>Program.cs yalnızca boş olmadığını kontrol eder; bu adrese hiç bağlanılmaz.</summary>
    public const string UnusedConnectionString = "Host=unused.invalid;Database=unused";

    public static WebApplicationFactory<Program> Create(string connectionString, Action<IWebHostBuilder>? configure = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            // UseSetting, Program.cs'in builder.Build()'den önceki okumasına (fail-fast kontrolü) ulaşır.
            builder.UseSetting("ConnectionStrings:Halisaha", connectionString);
            // Her host kendi rastgele anahtarını alır (L6): repoda bilinen bir test anahtarı durmaz.
            // Issuer, audience ve süre uygulamanın appsettings.json'ından gelir.
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)));
            // Test sunucusu istemci IP'si vermez: bütün testler tek kovaya (unknown) düşer ve ortak host'ta kota
            // dolardı. Limit burada pratikte sınırsız; limitin kendisi AuthRateLimitingTests'te düşük limitle denenir.
            builder.UseSetting("RateLimiting:Auth:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Kod araması da aynı tek kovaya düşer (Dilim 10); limitin kendisi PlayerCodeEndpointTests'te düşük limitle denenir.
            builder.UseSetting("RateLimiting:PlayerCode:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("RateLimiting:FriendLink:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("RateLimiting:PhoneAlert:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("RateLimiting:PublicMatch:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Oturum yenileme de (Dilim 11); limitin kendisi RefreshEndpointTests'te düşük limitle denenir.
            builder.UseSetting("RateLimiting:Refresh:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // İlan çözümleme de (Dilim 19); limitin kendisi ListingParseEndpointTests'te düşük limitle denenir.
            // Model ayarları testte sabit (Dilim 19 kapanışı): geliştiricinin penceresindeki Ai__Provider=Fake host'u açılışta
            // durduruyordu (Fake yalnızca Development'ta), Ai__ApiKey ise testleri gerçek Groq'a gönderip kotayı harcardı (ölçüldü).
            // Model isteyen testler sahte parser'ı ConfigureTestServices ile koyar.
            builder.UseSetting("Ai:Provider", "Groq");
            builder.UseSetting("Push:ServiceAccount", ""); // aynı neden: testler gerçek telefonlara sinyal göndermesin
            builder.UseSetting("Ai:ApiKey", "");
            builder.UseSetting("RateLimiting:ListingParse:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Bildirim temizliği (Dilim 21) kapalı: ileri alınmış saatli bir host, paylaşılan veritabanında başka testlerin satırlarını
            // "30 günden eski" sayıp silerdi. Temizliğin kendisi NotificationCleanupTests'te açılarak denenir.
            builder.UseSetting("Notifications:Cleanup:Enabled", "false");
            // Dilim 22: MVP açıklama işi de; testler handler'ı kendi saatleriyle doğrudan çağırır.
            builder.UseSetting("Mvp:Reveal:Enabled", "false");
            // Dilim 35: haftalık maç ve hatırlatma işi de.
            builder.UseSetting("Matches:Schedule:Enabled", "false");
            // Dilim 23a: e-posta ayarları geçerli ama hiçbir yere gitmez; gönderilenler RecordingEmailTransport'ta (tek örnek, host'tan
            // okunur: Factory.Services.GetRequiredService<RecordingEmailTransport>()).
            builder.UseSetting("Email:PublicBaseUrl", "https://halisaha.test");
            builder.UseSetting("Email:FromAddress", "no-reply@halisaha.test");
            builder.UseSetting("Email:SupportAddress", "destek@halisaha.test");
            builder.UseSetting("Email:Smtp:Host", "smtp.unused.invalid");
            // Şifremi unuttum da tek kovaya düşer; limitin kendisi ForgotPasswordEndpointTests'te düşük limitle denenir.
            builder.UseSetting("RateLimiting:PasswordReset:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // Dilim 27: müsaitlik ve havuz da; limitin kendisi AvailabilityEndpointTests'te düşük limitle denenir.
            builder.UseSetting("RateLimiting:Availability:PermitLimit", int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<RecordingEmailTransport>();
                services.Replace(ServiceDescriptor.Singleton<IEmailTransport>(sp => sp.GetRequiredService<RecordingEmailTransport>()));
            });
            configure?.Invoke(builder);
        });
}
