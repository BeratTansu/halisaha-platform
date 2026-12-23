using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Halisaha.Infrastructure.Persistence;

/// <summary>
/// "Uygulama bir isteği cevaplayabilir mi?" (Dilim 28). Yalnızca bağlantıya bakmak yetmez: migrate edilmemiş veritabanı bağlantıyı
/// kabul eder ama kayıt ekranı il listesinde 500 alır (22 Aralık'ta ölçüldü). Bu yüzden il tablosundan bir satır istenir; bağlantı,
/// şema ve seed tek ucuz sorguda denenmiş olur.
/// </summary>
public sealed class DatabaseHealthCheck(HalisahaDbContext context) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext healthCheck, CancellationToken cancellationToken = default) =>
        // Hata fırlarsa HealthCheckService yakalar: Unhealthy, ayrıntı yalnızca log'da.
        await context.Provinces.AnyAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The province list is empty: run the migrate command.");
}
