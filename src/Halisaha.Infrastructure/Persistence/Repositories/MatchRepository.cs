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
            .Include(m => m.Guests)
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

        // 1. cümle: yalnızca kilit. İkinci komut burada bekler.
        if (await LockAsync([matchId], cancellationToken) == 0)
        {
            return null;
        }

        // 2. cümle: yükleme, kilit alındıktan SONRA başlar. READ COMMITTED'da her cümle kendi başladığı anın verisini
        // görür: bekleyen komut, öncekinin eklediği katılımcıları burada görür. Kilit ile yükleme tek cümlede
        // (FOR UPDATE + Include) olsaydı PostgreSQL beklemeden sonra yalnızca kilitli satırı tazelerdi; kadro bayat
        // kalırdı.
        var match = await context.Matches
            .Include(m => m.Participations)
            .Include(m => m.Guests)
            .SingleAsync(m => m.Id == matchId, cancellationToken);
        await LoadPairingsAsync([match], cancellationToken);
        return match;
    }

    /// <summary>
    /// Maçları ve (Karar 42, Paket 2) bağlı oldukları rakip maçları tek cümlede, Id sırasıyla kilitler: "aynı kişi iki tarafta olamaz" ve
    /// ortak skor ancak ikisi de dururken denetlenir. Bağ okunurken bekleyen bir kabul araya girerse <see cref="LoadPairingsAsync"/> yakalar.
    /// </summary>
    private async Task<int> LockAsync(Guid[] ids, CancellationToken cancellationToken) =>
        (await context.Database
            .SqlQuery<int>(
                $"""
                SELECT 1 AS "Value" FROM "Matches"
                WHERE "Id" = ANY({ids}) OR "PairingId" IN (SELECT "PairingId" FROM "Matches" WHERE "Id" = ANY({ids}))
                ORDER BY "Id" FOR NO KEY UPDATE
                """)
            .ToListAsync(cancellationToken)).Count;

    private async Task LoadPairingsAsync(IReadOnlyCollection<Match> matches, CancellationToken cancellationToken)
    {
        var ids = matches.Where(m => m.PairingId is not null).Select(m => m.PairingId!.Value).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        // Kilidi beklerken bağlanmış maçın rakibi kilitlenmemiş olabilir. Kabul edilen teklif iki takımı da kilitler ve nadirdir: kullanıcı yeniden dener.
        await LockAsync([.. matches.Select(m => m.Id)], cancellationToken);
        await context.MatchPairings
            .Include(p => p.Matches).ThenInclude(m => m.Participations)
            .Include(p => p.Matches).ThenInclude(m => m.Guests)
            .Where(p => ids.Contains(p.Id))
            .AsSplitQuery()
            .LoadAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Match>> GetManyForUpdateAsync(IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(matchIds);
        if (context.Database.CurrentTransaction is null || context.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException(
                "GetManyForUpdateAsync must be the first read inside an open transaction (see GetForUpdateAsync).");
        }

        if (matchIds.Count == 0)
        {
            return [];
        }

        var ids = matchIds.Distinct().Order().ToArray();

        // 1. cümle: kilitler, Id sırasıyla (ORDER BY satırlar kilitlenmeden önce uygulanır). Aynı maçları kilitleyen
        // başka bir komut da tek tek GetForUpdateAsync'le gelir; sıra sabit olunca karşılıklı bekleme oluşmaz.
        await LockAsync(ids, cancellationToken);

        // 2. cümle: yükleme kilitten sonra (GetForUpdateAsync'teki gerekçe).
        var loaded = await context.Matches
            .Include(m => m.Participations)
            .Include(m => m.Guests)
            .Where(m => ids.Contains(m.Id))
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);
        await LoadPairingsAsync(loaded, cancellationToken);
        return loaded;
    }
}
