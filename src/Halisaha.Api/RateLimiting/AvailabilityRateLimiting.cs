using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>Müsaitlik ve havuz uçlarının limiti (Dilim 27). Değer appsettings.json'da.</summary>
public sealed class AvailabilityRateLimitOptions
{
    public const string SectionName = "RateLimiting:Availability";

    /// <summary>Bir dakikalık pencerede aynı istemciden kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 30;
}

/// <summary>
/// <c>/api/me/availability</c> uçları ve <c>GET …/pool-suggestions</c> dakikada 30 (Dilim 27); auth limitinin dışında. Bölüm IP'ye
/// göre, diğer limitler gibi: limiter kimlik doğrulamadan önce çalışır, kullanıcıyı henüz bilmez. Kota yalnızca gürültüyü keser
/// (form ve havuz sekmesi elle açılır); 429 gövdesi auth limitinin OnRejected'ından.
/// </summary>
internal static class AvailabilityRateLimiting
{
    public const string PolicyName = "availability";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddAvailabilityRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<AvailabilityRateLimitOptions>()
            .BindConfiguration(AvailabilityRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{AvailabilityRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<AvailabilityRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
