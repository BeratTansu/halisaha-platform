using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>İlan çözümlemenin limiti (Dilim 19). Değer appsettings.json'da.</summary>
public sealed class ListingParseRateLimitOptions
{
    public const string SectionName = "RateLimiting:ListingParse";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 10;
}

/// <summary>
/// İlan çözümleme IP başına dakikada 10 (karar 19-3). IP başına, kullanıcı başına değil: rate limiter kimlik doğrulamadan önce
/// çalışır (Dilim 5 kararı), o anda kullanıcı belli değildir. Asıl para/kota koruması uygulama çapındaki günlük tavan
/// (<c>Ai:DailyLimit</c>); bu, tek istemcinin tavanı dakikalar içinde bitirmesini önler. 429 gövdesi ve Retry-After auth
/// limitinin <c>OnRejected</c>'ından (tek yer). Kendi kotası var: maç açmayı ve girişi engellemez.
/// </summary>
internal static class ListingParseRateLimiting
{
    public const string PolicyName = "listing-parse";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddListingParseRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<ListingParseRateLimitOptions>()
            .BindConfiguration(ListingParseRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{ListingParseRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<ListingParseRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
