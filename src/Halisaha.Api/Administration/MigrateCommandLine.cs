using Halisaha.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Administration;

/// <summary>
/// Şemayı ve il/ilçe verisini güncelleyen deploy adımı (Dilim 28): <c>dotnet Halisaha.Api.dll migrate</c>. HTTP sunucusu açılmaz.
/// Sırası: yedek → migrate → yeni sürüm.
/// <list type="bullet">
/// <item>Uygulama açılırken kendiliğinden migrate etmez: şemayı değiştiren rol ile uygulamanın sınırlı rolü ayrı kalsın, hatalı bir
/// migration uygulamayı açılıp kapanma döngüsüne sokmasın. Bağlantı bu yüzden komuta özel verilir
/// (<c>ConnectionStrings__Halisaha</c>, tabloların sahibi olan rolle).</item>
/// <item>SQL script yerine <c>MigrateAsync</c>: il ve ilçe listesi de aynı adımda gelir. Bekleyen migration yoksa yalnızca listeyi
/// eşitler; tekrar çalıştırmak zararsızdır.</item>
/// <item>İlk çalıştırmada, tablo hiç yokken EF geçmiş tablosunu arar ve log'a "Failed executing DbCommand … __EFMigrationsHistory"
/// yazar. Hata değildir; sonucu son satır ve çıkış kodu söyler.</item>
/// </list>
/// </summary>
internal static class MigrateCommandLine
{
    public const string Verb = "migrate";

    public const int Success = 0;

    /// <summary>Veritabanına ulaşılamadı ya da bir migration hata verdi: yeni sürüm başlatılmamalı.</summary>
    public const int Failed = 1;

    public static async Task<int> RunAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<HalisahaDbContext>();

        try
        {
            var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
            await context.Database.MigrateAsync(cancellationToken);
            logger.LogInformation(
                "Database is up to date: {MigrationCount} migration(s) applied, {ProvinceCount} provinces.",
                pending.Count, await context.Provinces.CountAsync(cancellationToken));
            return Success;
        }
        catch (Exception exception)
        {
            // Ne olursa olsun çıkış kodu: deploy betiği buna bakıp durur. Bağlantı metni (parola) hatada yer almaz (Npgsql).
            logger.LogError(exception, "Migration failed; do not start the new version.");
            return Failed;
        }
    }
}
