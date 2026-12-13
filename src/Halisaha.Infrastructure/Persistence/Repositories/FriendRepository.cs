using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IFriendRepository"/>
internal sealed class FriendRepository(HalisahaDbContext context) : IFriendRepository
{
    public async Task<IReadOnlySet<Guid>> LockPlayersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "LockPlayersAsync takes row locks that last until the transaction ends. " +
                "Call it inside IUnitOfWork.ExecuteInTransactionAsync.");
        }

        if (context.ChangeTracker.Entries().Any())
        {
            throw new InvalidOperationException(
                "LockPlayersAsync must be the first read of the unit of work: entities are already tracked, so " +
                "something was read before the lock and may be stale.");
        }

        var ids = userIds.Distinct().Order().ToArray();

        // Id sırasıyla: aynı iki oyuncuyu kilitleyen iki komut karşılıklı beklemez (maç kilidindeki kural). Silinmiş profil de
        // kilitlenir (sıra bozulmasın) ama dönmez.
        var rows = await context.Database
            .SqlQuery<LockedProfile>(
                $"SELECT \"UserId\", \"DeletedAt\" IS NOT NULL AS \"IsDeleted\" FROM \"PlayerProfiles\" WHERE \"UserId\" = ANY({ids}) ORDER BY \"UserId\" FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);

        return rows.Where(r => !r.IsDeleted).Select(r => r.UserId).ToHashSet();
    }

    public async Task<FriendPair> GetPairAsync(Guid first, Guid second, CancellationToken cancellationToken)
    {
        var (a, b) = Friendship.Order(first, second);
        var friendship = await context.Friendships.SingleOrDefaultAsync(f => f.UserAId == a && f.UserBId == b, cancellationToken);
        var blocked = await context.UserBlocks.AnyAsync(
            x => (x.BlockerId == first && x.BlockedId == second) || (x.BlockerId == second && x.BlockedId == first), cancellationToken);
        var requests = await context.FriendRequests
            .Where(r => (r.SenderId == first && r.RecipientId == second) || (r.SenderId == second && r.RecipientId == first))
            .ToListAsync(cancellationToken);
        return new FriendPair(friendship, blocked, requests);
    }

    public Task<int> CountFriendsAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Friendships.CountAsync(f => f.UserAId == userId || f.UserBId == userId, cancellationToken);

    public Task<int> CountRequestsSentSinceAsync(Guid senderId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.FriendRequests.CountAsync(r => r.SenderId == senderId && r.CreatedAt >= since, cancellationToken);

    public Task<FriendLink?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken) =>
        context.FriendLinks.SingleOrDefaultAsync(l => l.Id == linkId, cancellationToken);

    // Tek UPDATE, hemen: aynı transaction'da eklenecek yeni bağlantıdan önce eskisi iptal edilmiş olur ("kişi başına tek etkin"
    // index'i, ekleme ile güncellemenin SaveChanges'taki sırasına bırakılmaz).
    public Task RevokeLinksAsync(Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.FriendLinks
            .Where(l => l.OwnerId == ownerId && l.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(l => l.RevokedAt, now), cancellationToken);

    public void Add(FriendLink link) => context.FriendLinks.Add(link);

    public void Add(FriendRequest request) => context.FriendRequests.Add(request);

    public void Add(Friendship friendship) => context.Friendships.Add(friendship);

    public void Remove(FriendRequest request) => context.FriendRequests.Remove(request);

    public void Remove(Friendship friendship) => context.Friendships.Remove(friendship);

    private sealed record LockedProfile(Guid UserId, bool IsDeleted);
}
