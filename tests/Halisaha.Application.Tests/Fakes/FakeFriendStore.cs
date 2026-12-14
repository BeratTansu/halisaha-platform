using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>
/// Dilim 26: arkadaşlık port'larının bellek içi sahtesi. Kilit sırası log'a yazılır ("friends.lock"), böylece bir handler'ın kilidi
/// transaction içinde ve ilk okuma olarak aldığı görülür. Kilitlenebilir oyuncular <see cref="Players"/>.
/// </summary>
public sealed class FakeFriendStore(CallLog log) : IFriendRepository, IFriendQueries
{
    public HashSet<Guid> Players { get; } = [];
    public List<Friendship> Friendships { get; } = [];
    public List<FriendRequest> Requests { get; } = [];
    public HashSet<(Guid Blocker, Guid Blocked)> Blocks { get; } = [];
    public List<FriendLink> Links { get; } = [];
    public Dictionary<(Guid Viewer, Guid Friend), FriendProfileRow> Profiles { get; } = [];

    public Task<FriendProfileRow?> GetProfileAsync(Guid viewerId, Guid friendId, CancellationToken cancellationToken) =>
        Task.FromResult(Profiles.GetValueOrDefault((viewerId, friendId)));

    Task<FriendLink?> IFriendRepository.GetLinkAsync(Guid linkId, CancellationToken cancellationToken) =>
        Task.FromResult(Links.SingleOrDefault(l => l.Id == linkId));

    public Task RevokeLinksAsync(Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Links.Where(l => l.OwnerId == ownerId).ToList().ForEach(l => l.Revoke(now));
        return Task.CompletedTask;
    }

    public void Add(FriendLink link) => Links.Add(link);

    public Task<bool> IsBlockedByAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken) =>
        Task.FromResult(Blocks.Contains((blockerId, blockedId)));

    public Task<int> UnblockAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken) =>
        Task.FromResult(Blocks.Remove((blockerId, blockedId)) ? 1 : 0);

    public Task<IReadOnlyList<Guid>> ListPendingInvitationMatchIdsAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    public Task<IReadOnlyList<MatchRequest>> GetPendingInvitationsAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MatchRequest>>([]);

    public Task<int> DeleteObsoleteAsync(
        DateTimeOffset rejectedBefore, DateTimeOffset pendingCreatedBefore, DateTimeOffset linkEndedBefore, CancellationToken cancellationToken) =>
        Task.FromResult(0);

    public void Add(UserBlock block) => Blocks.Add((block.BlockerId, block.BlockedId));

    public Dictionary<Guid, Halisaha.Application.Queries.Matches.FriendsInMatchResult> InMatch { get; } = [];

    public Task<IReadOnlyDictionary<Guid, Halisaha.Application.Queries.Matches.FriendsInMatchResult>> FriendsInMatchesAsync(
        Guid viewerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Halisaha.Application.Queries.Matches.FriendsInMatchResult>>(
            InMatch.Where(x => matchIds.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value));

    public Task<int> CountOpenIncomingRequestsAsync(Guid recipientId, DateTimeOffset sentAfter, CancellationToken cancellationToken) =>
        Task.FromResult(Requests.Count(r => r.RecipientId == recipientId && r.Status == Domain.Enums.FriendRequestStatus.Pending && r.CreatedAt > sentAfter));

    public Task<bool> AreFriendsAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        Task.FromResult(Friendships.Any(f => f.Involves(first) && f.Involves(second)));

    public Task<IReadOnlyList<BlockedPlayerResult>> ListBlocksAsync(Guid blockerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<BlockedPlayerResult>>(
            Blocks.Where(b => b.Blocker == blockerId).Select(b => new BlockedPlayerResult(b.Blocked, "Test O.", DateTimeOffset.UnixEpoch)).ToList());

    public Task<FriendLinkRow?> GetOwnLinkAsync(Guid ownerId, CancellationToken cancellationToken) =>
        Task.FromResult(Links.Where(l => l.OwnerId == ownerId && l.RevokedAt == null).Select(Row).SingleOrDefault());

    Task<FriendLinkRow?> IFriendQueries.GetLinkAsync(Guid linkId, CancellationToken cancellationToken) =>
        Task.FromResult(Links.Where(l => l.Id == linkId).Select(Row).SingleOrDefault());

    public Task<bool> IsBlockedAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        Task.FromResult(Blocks.Contains((first, second)) || Blocks.Contains((second, first)));

    private static FriendLinkRow? Row(FriendLink l) => new(l.Id, l.OwnerId, "Test O.", l.ExpiresAt, l.RevokedAt, l.JoinedCount);

    public Task<IReadOnlySet<Guid>> LockPlayersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        log.Record("friends.lock");
        return Task.FromResult<IReadOnlySet<Guid>>(userIds.Where(Players.Contains).ToHashSet());
    }

    public Task<FriendPair> GetPairAsync(Guid first, Guid second, CancellationToken cancellationToken) =>
        Task.FromResult(new FriendPair(
            Friendships.SingleOrDefault(f => f.Involves(first) && f.Involves(second)),
            Blocks.Contains((first, second)) || Blocks.Contains((second, first)),
            Requests.Where(r => (r.SenderId == first && r.RecipientId == second) || (r.SenderId == second && r.RecipientId == first)).ToList()));

    public Task<int> CountFriendsAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Friendships.Count(f => f.Involves(userId)));

    public Task<int> CountRequestsSentSinceAsync(Guid senderId, DateTimeOffset since, CancellationToken cancellationToken) =>
        Task.FromResult(Requests.Count(r => r.SenderId == senderId && r.CreatedAt >= since));

    public void Add(FriendRequest request) => Requests.Add(request);
    public void Add(Friendship friendship) => Friendships.Add(friendship);
    public void Remove(FriendRequest request) => Requests.Remove(request);
    public void Remove(Friendship friendship) => Friendships.Remove(friendship);

    public Task<IReadOnlyList<FriendResult>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FriendResult>>(Friendships.Where(f => f.Involves(userId))
            .Select(f => new FriendResult(f.OtherOf(userId), "Test O.", Domain.Enums.Position.Forward, f.CreatedAt)).ToList());

    public Task<IReadOnlyList<FriendRequestRow>> ListRequestsAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FriendRequestRow>>(Requests.Where(r => r.SenderId == userId || r.RecipientId == userId)
            .Select(r => new FriendRequestRow(r, "Test O.", Domain.Enums.Position.Forward)).ToList());

    public Task<(Guid SenderId, Guid RecipientId)?> GetRequestPairAsync(Guid requestId, CancellationToken cancellationToken) =>
        Task.FromResult(Requests.SingleOrDefault(r => r.Id == requestId) is { } r ? ((Guid, Guid)?)(r.SenderId, r.RecipientId) : null);
}
