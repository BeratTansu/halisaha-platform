using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>Davet bağlantısı uçlarının limiti (Dilim 26). Değer appsettings.json'da.</summary>
public sealed class FriendLinkRateLimitOptions
{
    public const string SectionName = "RateLimiting:FriendLink";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 20;
}

/// <summary>
/// Davet bağlantısı önizlemesi ve kabulü IP başına dakikada 20 (Dilim 26). Önizleme girişsiz açıldığı için belirteç denemeye
/// karşı; belirteç zaten imzalı (tahmin edilemez), kota yalnızca gürültüyü keser. 429 gövdesi auth limitinin OnRejected'ından.
/// </summary>
internal static class FriendLinkRateLimiting
{
    public const string PolicyName = "friend-link";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddFriendLinkRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<FriendLinkRateLimitOptions>()
            .BindConfiguration(FriendLinkRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{FriendLinkRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<FriendLinkRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
