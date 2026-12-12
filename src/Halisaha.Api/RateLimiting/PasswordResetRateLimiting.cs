using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>"Şifremi unuttum" limiti (Dilim 23a). Değer appsettings.json'da.</summary>
public sealed class PasswordResetRateLimitOptions
{
    public const string SectionName = "RateLimiting:PasswordReset";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 5;
}

/// <summary>
/// Sıfırlama maili isteği IP başına dakikada 5 (Dilim 23a). Her istek bir mail gönderebilir: limit, bir makineden çok
/// sayıda adrese mail yağdırmayı (ve sağlayıcının günlük kotasını bitirmeyi) durdurur. Aynı adrese gelen sel ayrıca adres
/// başına sınırlı (PasswordResetThrottle). Kendi kotası var: giriş kotasını tüketmez. 429 gövdesi auth limitinin
/// <c>OnRejected</c>'ından.
/// </summary>
internal static class PasswordResetRateLimiting
{
    public const string PolicyName = "password-reset";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddPasswordResetRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<PasswordResetRateLimitOptions>()
            .BindConfiguration(PasswordResetRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{PasswordResetRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<PasswordResetRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
