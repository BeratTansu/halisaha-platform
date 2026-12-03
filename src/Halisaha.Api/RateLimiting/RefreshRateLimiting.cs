using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>Oturum endpoint'lerinin (yenileme, çıkış) limiti (Dilim 11). Değer appsettings.json'da.</summary>
public sealed class RefreshRateLimitOptions
{
    public const string SectionName = "RateLimiting:Refresh";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 30;
}

/// <summary>
/// Yenileme ve çıkış IP başına dakikada 30 (Dilim 11). Normal kullanım bunun çok altında: her sekme 15 dakikada bir
/// ve her sayfa açılışında bir kez yeniler. Limit, rastgele token deneyen birini yavaşlatır (256 bitlik değeri tahmin
/// etmek zaten mümkün değil) ve veritabanını gereksiz yükten korur. Login'den ayrı kota: yurtta 50 kişinin
/// yenilemesi kimsenin girişini engellemez. 429 gövdesi ve Retry-After auth limitinin <c>OnRejected</c>'ından gelir.
/// </summary>
internal static class RefreshRateLimiting
{
    public const string PolicyName = "refresh";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddRefreshRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<RefreshRateLimitOptions>()
            .BindConfiguration(RefreshRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{RefreshRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<RefreshRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
