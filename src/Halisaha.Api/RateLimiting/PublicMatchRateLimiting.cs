using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>Misafirin maç okuma limiti. Değer appsettings.json'da.</summary>
public sealed class PublicMatchRateLimitOptions
{
    public const string SectionName = "RateLimiting:PublicMatch";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 120;
}

/// <summary>
/// Misafirin gezinmesi IP başına dakikada 120. Mobil operatörde ve yurtta çok kişi aynı IP'den çıkar, bir kişi de sayfa başına bir iki
/// istek yapar: davet bağlantısının 20'si gezen insanı durdururdu. Bütün ilanları hızla çekip kopyalamayı yavaşlatır.
/// </summary>
internal static class PublicMatchRateLimiting
{
    public const string PolicyName = "public-match";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddPublicMatchRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<PublicMatchRateLimitOptions>()
            .BindConfiguration(PublicMatchRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{PublicMatchRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<PublicMatchRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
