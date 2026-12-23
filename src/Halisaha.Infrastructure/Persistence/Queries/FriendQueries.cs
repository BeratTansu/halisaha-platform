using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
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
               // Parti 2 (D3): askıdaki arkadaş listeden sessizce düşer; arkadaşlık satırı kalır, askı kalkınca geri gelir.
               join profile in context.ActivePlayerProfiles on friendId equals profile.UserId
               orderby user.ShortName, friendId
               select new FriendResult(friendId, user.ShortName, profile.PreferredPosition, friendship.CreatedAt)
               {
                   Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                       ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                       : null,
               })
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FriendRequestRow>> ListRequestsAsync(Guid userId, CancellationToken cancellationToken) =>
        await (from request in context.FriendRequests.AsNoTracking()
               where request.SenderId == userId || request.RecipientId == userId
               let otherId = request.SenderId == userId ? request.RecipientId : request.SenderId
               join user in context.Users on otherId equals user.Id
               // Parti 2 (D7): askıdakiyle bekleyen istekler görünmez ama silinmez; askı kalkınca döner.
               join profile in context.ActivePlayerProfiles on otherId equals profile.UserId
               select new FriendRequestRow(request, user.ShortName, profile.PreferredPosition))
            .ToListAsync(cancellationToken);

    public Task<FriendProfileRow?> GetProfileAsync(Guid viewerId, Guid friendId, CancellationToken cancellationToken)
    {
        var (a, b) = Domain.Entities.Friendship.Order(viewerId, friendId);
        return (from friendship in context.Friendships
                where friendship.UserAId == a && friendship.UserBId == b && viewerId != friendId
                join user in context.Users on friendId equals user.Id
                // Parti 2: askıdaki arkadaşın profili 404 (arkadaşın değilmiş gibi; askıda olduğu söylenmez, D4).
                join profile in context.ActivePlayerProfiles on friendId equals profile.UserId
                select new FriendProfileRow(
                    friendId,
                    user.ShortName,
                    friendship.CreatedAt,
                    profile.ShowProfileToFriends,
                    profile.PreferredPosition,
                    profile.SecondaryPosition,
                    profile.Side,
                    profile.SkillLevel,
                    // GetMe ve kadrodaki sayımla aynı (Dilim 22): "geldi" olduğu tamamlanmış maçlar, MVP seçildiği maçlar.
                    context.Matches.Count(m => m.Status == Domain.Enums.MatchStatus.Completed
                        && m.Participations.Any(p => p.PlayerId == friendId && p.Attendance == Domain.Enums.Attendance.Present)),
                    context.Matches.SelectMany(m => m.Mvps).Count(x => x.PlayerId == friendId))
                {
                    // StatsQueries'teki toplamla aynı: tamamlanmış maç, "geldi", onaylanmış değer.
                    Goals = context.Matches.Where(m => m.Status == Domain.Enums.MatchStatus.Completed).SelectMany(m => m.Participations)
                        .Where(p => p.PlayerId == friendId && p.Attendance == Domain.Enums.Attendance.Present).Sum(p => p.ApprovedGoals ?? 0),
                    Assists = context.Matches.Where(m => m.Status == Domain.Enums.MatchStatus.Completed).SelectMany(m => m.Participations)
                        .Where(p => p.PlayerId == friendId && p.Attendance == Domain.Enums.Attendance.Present).Sum(p => p.ApprovedAssists ?? 0),
                    Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                        ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                        : null,
                })
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<FriendLinkRow?> GetOwnLinkAsync(Guid ownerId, CancellationToken cancellationToken) =>
        Links(l => l.OwnerId == ownerId && l.RevokedAt == null).SingleOrDefaultAsync(cancellationToken);

    public Task<FriendLinkRow?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken) =>
        Links(l => l.Id == linkId).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Halisaha.Application.Queries.Matches.FriendsInMatchResult>> FriendsInMatchesAsync(
        Guid viewerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        var ids = matchIds.Distinct().ToList();
        var rows = await (from participation in context.Set<Domain.Entities.MatchParticipation>()
                          where ids.Contains(participation.MatchId) && participation.PlayerId != viewerId
                                && context.Friendships.Any(f => (f.UserAId == viewerId && f.UserBId == participation.PlayerId)
                                                             || (f.UserBId == viewerId && f.UserAId == participation.PlayerId))
                                && context.ActivePlayerProfiles.Any(p => p.UserId == participation.PlayerId)
                          join user in context.Users on participation.PlayerId equals user.Id
                          select new { participation.MatchId, user.ShortName })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.MatchId)
            .ToDictionary(
                g => g.Key,
                g => new Halisaha.Application.Queries.Matches.FriendsInMatchResult(
                    g.Select(r => r.ShortName).Order(StringComparer.Ordinal).First(), g.Count()));
    }

    public Task<int> CountOpenIncomingRequestsAsync(Guid recipientId, DateTimeOffset sentAfter, CancellationToken cancellationToken) =>
        context.FriendRequests.CountAsync(
            r => r.RecipientId == recipientId && r.Status == Domain.Enums.FriendRequestStatus.Pending && r.CreatedAt > sentAfter
                 && context.ActivePlayerProfiles.Any(p => p.UserId == r.SenderId),
            cancellationToken);

    public Task<bool> AreFriendsAsync(Guid first, Guid second, CancellationToken cancellationToken)
    {
        var (a, b) = Domain.Entities.Friendship.Order(first, second);
        return context.Friendships.AnyAsync(f => f.UserAId == a && f.UserBId == b, cancellationToken);
    }

    public async Task<IReadOnlyList<BlockedPlayerResult>> ListBlocksAsync(Guid blockerId, CancellationToken cancellationToken) =>
        await (from block in context.UserBlocks
               where block.BlockerId == blockerId
               join user in context.Users on block.BlockedId equals user.Id
               orderby block.CreatedAt descending, block.BlockedId
               select new BlockedPlayerResult(block.BlockedId, user.ShortName, block.CreatedAt))
            .ToListAsync(cancellationToken);

    public Task<bool> IsBlockedAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        context.UserBlocks.AnyAsync(
            b => (b.BlockerId == first && b.BlockedId == second) || (b.BlockerId == second && b.BlockedId == first), cancellationToken);

    private IQueryable<FriendLinkRow> Links(System.Linq.Expressions.Expression<Func<Halisaha.Domain.Entities.FriendLink, bool>> filter) =>
        from link in context.FriendLinks.Where(filter)
        join owner in context.Users on link.OwnerId equals owner.Id
        // Parti 2: askıdakinin bağlantısı geçersiz görünür (404 friend.link_invalid); satır kalır, askı kalkınca yeniden çalışır.
        where context.ActivePlayerProfiles.Any(p => p.UserId == link.OwnerId)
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
