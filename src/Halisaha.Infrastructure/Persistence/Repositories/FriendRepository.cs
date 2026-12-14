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

        // Id sırasıyla: aynı iki oyuncuyu kilitleyen iki komut karşılıklı beklemez (maç kilidindeki kural). Silinmiş ya da askıdaki
        // profil de kilitlenir (sıra bozulmasın) ama dönmez: etkin profil (ActivePlayerProfiles ile aynı tanım).
        var rows = await context.Database
            .SqlQuery<LockedProfile>(
                $"SELECT \"UserId\", (\"DeletedAt\" IS NULL AND \"SuspendedAt\" IS NULL) AS \"IsActive\" FROM \"PlayerProfiles\" WHERE \"UserId\" = ANY({ids}) ORDER BY \"UserId\" FOR NO KEY UPDATE")
            .ToListAsync(cancellationToken);

        return rows.Where(r => r.IsActive).Select(r => r.UserId).ToHashSet();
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

    public Task<bool> IsBlockedByAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken) =>
        context.UserBlocks.AnyAsync(b => b.BlockerId == blockerId && b.BlockedId == blockedId, cancellationToken);

    public Task<int> UnblockAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken) =>
        context.UserBlocks.Where(b => b.BlockerId == blockerId && b.BlockedId == blockedId).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListPendingInvitationMatchIdsAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        await PendingInvitationsBetween(first, second).AsNoTracking().Select(r => r.MatchId).Distinct().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MatchRequest>> GetPendingInvitationsAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        await PendingInvitationsBetween(first, second).ToListAsync(cancellationToken);

    private IQueryable<MatchRequest> PendingInvitationsBetween(Guid first, Guid second) =>
        from request in context.MatchRequests
        join match in context.Matches on request.MatchId equals match.Id
        where request.Type == Domain.Enums.RequestType.Invitation
              && request.Status == Domain.Enums.RequestStatus.Pending
              && ((match.OrganizerUserId == first && request.PlayerId == second)
                  || (match.OrganizerUserId == second && request.PlayerId == first))
        select request;

    public async Task<int> DeleteObsoleteAsync(
        DateTimeOffset rejectedBefore, DateTimeOffset pendingCreatedBefore, DateTimeOffset linkEndedBefore, CancellationToken cancellationToken)
    {
        var requests = await context.FriendRequests
            .Where(r => (r.Status == Domain.Enums.FriendRequestStatus.Rejected && r.RespondedAt < rejectedBefore)
                        || (r.Status == Domain.Enums.FriendRequestStatus.Pending && r.CreatedAt < pendingCreatedBefore))
            .ExecuteDeleteAsync(cancellationToken);
        var links = await context.FriendLinks
            .Where(l => l.ExpiresAt < linkEndedBefore || l.RevokedAt < linkEndedBefore)
            .ExecuteDeleteAsync(cancellationToken);
        return requests + links;
    }

    public void Add(UserBlock block) => context.UserBlocks.Add(block);

    public void Add(FriendLink link) => context.FriendLinks.Add(link);

    public void Add(FriendRequest request) => context.FriendRequests.Add(request);

    public void Add(Friendship friendship) => context.Friendships.Add(friendship);

    public void Remove(FriendRequest request) => context.FriendRequests.Remove(request);

    public void Remove(Friendship friendship) => context.Friendships.Remove(friendship);

    private sealed record LockedProfile(Guid UserId, bool IsActive);
}
