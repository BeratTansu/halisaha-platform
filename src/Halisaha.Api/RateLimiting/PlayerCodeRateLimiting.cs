using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>Oyuncu kodu aramasının limiti (Dilim 10). Değer appsettings.json'da.</summary>
public sealed class PlayerCodeRateLimitOptions
{
    public const string SectionName = "RateLimiting:PlayerCode";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen arama (en az 1).</summary>
    public int PermitLimit { get; set; } = 20;
}

/// <summary>
/// Kod araması IP başına dakikada 20 (Dilim 10). IP başına, kullanıcı başına değil: rate limiter kimlik doğrulamadan
/// önce çalışır (Dilim 5 kararı: limiti aşan istek token doğrulamasına ulaşmaz), o anda kullanıcı belli değildir. Kod
/// 8 karakter olduğu için (PlayerCodes) çok IP'den deneme de pratikte sonuç vermez. 429 gövdesi ve Retry-After
/// auth limitinin <c>OnRejected</c>'ından gelir (tek yer). Kendi kotası var: kod aramak girişi engellemez.
/// </summary>
internal static class PlayerCodeRateLimiting
{
    public const string PolicyName = "player-code";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddPlayerCodeRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<PlayerCodeRateLimitOptions>()
            .BindConfiguration(PlayerCodeRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{PlayerCodeRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<PlayerCodeRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
