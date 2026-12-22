using System.Diagnostics;
using Halisaha.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Yarış testlerinin adımları (Dilim 28). Şansa bırakılmaz: test, oyuncunun profil kilidini kendi transaction'ında tutar, istekleri
/// gönderir, "ya bitti ya kilitte bekliyor" anını görür ve ancak o zaman commit eder. Kilit almayan kod o arada eski hâli okuyup
/// biter (kırmızı); kilit alan kod bekler ve commit'ten sonraki hâli görür (yeşil).
/// </summary>
public static class LockSteps
{
    /// <summary>
    /// Profili kilitler, <paramref name="change"/>'i henüz commit etmeden yazar, <paramref name="send"/>'in istekleri kilide dayanınca
    /// (ya da beklemeden bitince) commit eder ve cevapları döner.
    /// </summary>
    public static Task<HttpResponseMessage[]> WhileProfileIsLockedAsync(
        this MatchScenario scene, Guid userId, Func<HalisahaDbContext, Task> change, Func<Task<HttpResponseMessage>[]> send) =>
        scene.QueryAsync(async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            await context.Database
                .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM \"PlayerProfiles\" WHERE \"UserId\" = {userId} FOR NO KEY UPDATE")
                .ToListAsync();
            await change(context);

            var requests = send();
            await WaitUntilDoneOrWaitingAsync(context, requests);

            await transaction.CommitAsync();
            return await Task.WhenAll(requests);
        });

    private static async Task WaitUntilDoneOrWaitingAsync(HalisahaDbContext context, Task[] requests)
    {
        var elapsed = Stopwatch.StartNew();
        while (requests.Count(r => !r.IsCompleted) > await CountWaitingAsync(context))
        {
            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(30), "The requests neither finished nor waited for the lock.");
            await Task.Delay(20);
        }
    }

    // Yalnızca bu veritabanında kilit bekleyen bağlantılar: aynı sunucuda başka test veritabanları da olabilir.
    private static Task<int> CountWaitingAsync(HalisahaDbContext context) =>
        context.Database.SqlQuery<int>(
            $"""
             SELECT count(DISTINCT w.pid)::int AS "Value"
             FROM pg_locks w
             WHERE NOT w.granted
               AND EXISTS (SELECT 1 FROM pg_locks held JOIN pg_database d ON d.oid = held.database
                           WHERE held.pid = w.pid AND d.datname = current_database())
             """).SingleAsync();
}
