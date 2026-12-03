using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Kaydetmez: yalnızca context'e ekler ya da izlenen hâliyle yükler. SaveChanges ve commit UnitOfWork'ün işidir.</summary>
internal sealed class MatchRepository(HalisahaDbContext context) : IMatchRepository
{
    // Katılımlar Match.Participations üzerinden aggregate'le birlikte eklenir; ayrı DbSet yok (Karar 10).
    public void Add(Match match)
    {
        ArgumentNullException.ThrowIfNull(match);
        context.Matches.Add(match);
    }

    public Task<Match?> GetWithRosterAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.Matches
            .AsNoTracking()
            .Include(m => m.Participations)
            .SingleOrDefaultAsync(m => m.Id == matchId, cancellationToken);

    public async Task<Match?> GetForUpdateAsync(Guid matchId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "GetForUpdateAsync needs an open transaction; without one the row lock is released at once. " +
                "Call it inside IUnitOfWork.ExecuteInTransactionAsync.");
        }

        if (context.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException(
                "GetForUpdateAsync must be the first read of the unit of work: entities are already tracked, so " +
                "something was read before the lock and may be stale.");
        }

        // 1. cümle: yalnızca kilit. İkinci komut burada bekler. Id parametre olarak gider (FormattableString).
        var locked = await context.Database
            .SqlQuery<int>($"SELECT 1 AS \"Value\" FROM \"Matches\" WHERE \"Id\" = {matchId} FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);

        if (locked.Count == 0)
        {
            return null;
        }

        // 2. cümle: yükleme, kilit alındıktan SONRA başlar. READ COMMITTED'da her cümle kendi başladığı anın verisini
        // görür: bekleyen komut, öncekinin eklediği katılımcıları burada görür. Kilit ile yükleme tek cümlede
        // (FOR UPDATE + Include) olsaydı PostgreSQL beklemeden sonra yalnızca kilitli satırı tazelerdi; kadro bayat
        // kalırdı.
        return await context.Matches
            .Include(m => m.Participations)
            .SingleAsync(m => m.Id == matchId, cancellationToken);
    }
}
