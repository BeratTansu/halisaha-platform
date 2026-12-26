using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.RateLimiting;

/// <summary>Telefonların bildirim uçlarının limiti. Değer appsettings.json'da.</summary>
public sealed class PhoneAlertRateLimitOptions
{
    public const string SectionName = "RateLimiting:PhoneAlert";

    /// <summary>Bir dakikalık pencerede aynı IP'den kabul edilen istek (en az 1).</summary>
    public int PermitLimit { get; set; } = 300;
}

/// <summary>
/// IP başına dakikada 300: her sinyalde her telefon bir kez okur, yurtta ve mobil operatörde çok telefon aynı IP'den çıkar. Uçlar girişsizdir
/// ama 256 bitlik anahtar ister; limit anahtar tahminine karşı değil, yükü sınırlamak için.
/// </summary>
internal static class PhoneAlertRateLimiting
{
    public const string PolicyName = "phone-alerts";

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    public static IServiceCollection AddPhoneAlertRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<PhoneAlertRateLimitOptions>()
            .BindConfiguration(PhoneAlertRateLimitOptions.SectionName)
            .Validate(options => options.PermitLimit >= 1, $"{PhoneAlertRateLimitOptions.SectionName}:PermitLimit must be at least 1.")
            .ValidateOnStart();

        services.Configure<RateLimiterOptions>(limiter => limiter.AddPolicy(PolicyName, httpContext =>
        {
            var permitLimit = httpContext.RequestServices.GetRequiredService<IOptions<PhoneAlertRateLimitOptions>>().Value.PermitLimit;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientPartitionKey.From(httpContext.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = Window, QueueLimit = 0 });
        }));

        return services;
    }
}
