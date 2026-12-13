using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Queries.Friends;

/// <summary>"Engellediklerim"de bir kişi.</summary>
public sealed record BlockedPlayerResult(Guid UserId, string DisplayName, DateTimeOffset BlockedAt);

public sealed record ListBlocksQuery(Guid ActorId);

public sealed class ListBlocksHandler(IFriendQueries friends)
{
    public Task<IReadOnlyList<BlockedPlayerResult>> HandleAsync(ListBlocksQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return friends.ListBlocksAsync(query.ActorId, cancellationToken);
    }
}
