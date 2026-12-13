using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Friends;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="IFriendQueries"/>
internal sealed class FriendQueries(HalisahaDbContext context) : IFriendQueries
{
    public async Task<IReadOnlyList<FriendResult>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from friendship in context.Friendships
               where friendship.UserAId == userId || friendship.UserBId == userId
               let friendId = friendship.UserAId == userId ? friendship.UserBId : friendship.UserAId
               join user in context.Users on friendId equals user.Id
               join profile in context.PlayerProfiles on friendId equals profile.UserId
               orderby user.ShortName, friendId
               select new FriendResult(friendId, user.ShortName, profile.PreferredPosition, friendship.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FriendRequestRow>> ListRequestsAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from request in context.FriendRequests.AsNoTracking()
               where request.SenderId == userId || request.RecipientId == userId
               let otherId = request.SenderId == userId ? request.RecipientId : request.SenderId
               join user in context.Users on otherId equals user.Id
               join profile in context.PlayerProfiles on otherId equals profile.UserId
               select new FriendRequestRow(request, user.ShortName, profile.PreferredPosition))
            .ToListAsync(cancellationToken);

    public Task<FriendLinkRow?> GetOwnLinkAsync(Guid ownerId, CancellationToken cancellationToken) =>
        Links(l => l.OwnerId == ownerId && l.RevokedAt == null).SingleOrDefaultAsync(cancellationToken);

    public Task<FriendLinkRow?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken) =>
        Links(l => l.Id == linkId).SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsBlockedAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        context.UserBlocks.AnyAsync(
            b => (b.BlockerId == first && b.BlockedId == second) || (b.BlockerId == second && b.BlockedId == first), cancellationToken);

    private IQueryable<FriendLinkRow> Links(System.Linq.Expressions.Expression<Func<Halisaha.Domain.Entities.FriendLink, bool>> filter) =>
        from link in context.FriendLinks.Where(filter)
        join owner in context.Users on link.OwnerId equals owner.Id
        select new FriendLinkRow(link.Id, link.OwnerId, owner.ShortName, link.ExpiresAt, link.RevokedAt, link.JoinedCount);

    public async Task<(Guid SenderId, Guid RecipientId)?> GetRequestPairAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var row = await context.FriendRequests
            .Where(r => r.Id == requestId)
            .Select(r => new { r.SenderId, r.RecipientId })
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.SenderId, row.RecipientId);
    }
}
