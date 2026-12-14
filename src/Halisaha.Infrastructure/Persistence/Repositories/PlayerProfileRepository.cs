using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Kaydetmez: yalnızca context'e ekler. SaveChanges ve commit UnitOfWork'ün işidir.</summary>
internal sealed class PlayerProfileRepository(HalisahaDbContext context) : IPlayerProfileRepository
{
    public void Add(PlayerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        context.PlayerProfiles.Add(profile);
    }

    // AsNoTracking yok: handler profili değiştirecek, EF değişikliği görüp UPDATE üretmeli.
    public Task<PlayerProfile?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        context.PlayerProfiles.SingleOrDefaultAsync(p => p.UserId == userId, cancellationToken);

    public async Task<ProfileLockState> LockAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "LockAsync takes a row lock that lasts until the transaction ends. Call it inside IUnitOfWork.ExecuteInTransactionAsync.");
        }

        if (context.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException(
                "LockAsync must be the first read of the unit of work: entities are already tracked, so something was read before the lock.");
        }

        // FriendRepository.LockPlayersAsync ile aynı kilit (FOR NO KEY UPDATE): arkadaşlık komutları ve askı aynı satırda sıraya girer.
        var rows = await context.Database
            .SqlQuery<LockedRow>(
                $"SELECT \"DeletedAt\" IS NOT NULL AS \"IsDeleted\", \"SuspendedAt\" IS NOT NULL AS \"IsSuspended\" FROM \"PlayerProfiles\" WHERE \"UserId\" = {userId} FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);

        return rows switch
        {
            [] => ProfileLockState.Missing,
            [{ IsDeleted: true }] => ProfileLockState.Deleted,
            [{ IsSuspended: true }] => ProfileLockState.Suspended,
            _ => ProfileLockState.Active,
        };
    }

    private sealed record LockedRow(bool IsDeleted, bool IsSuspended);
}
