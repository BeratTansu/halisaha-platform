using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Chat;

public sealed record GetMatchChatQuery(Guid ActorId, Guid MatchId, DateTimeOffset? Before);

/// <summary>Kadronun sohbeti: son 50 mesaj. 404 maç yok; 403 <c>chat.not_on_roster</c>.</summary>
public sealed class GetMatchChatHandler(IChatStore chat, TimeProvider timeProvider)
{
    public const int PageSize = 50;

    public async Task<ChatThreadResult> HandleAsync(GetMatchChatQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var match = await chat.GetMatchAsync(query.MatchId, query.ActorId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        if (!match.OnRoster)
        {
            throw ChatPolicy.NotOnRoster();
        }

        var rows = await chat.ListMatchAsync(query.MatchId, query.ActorId, query.Before, PageSize + 1, cancellationToken);
        return new ChatThreadResult(
            match.VenueName, match.StartsAt, null, ChatPolicy.CanWriteToMatch(match.StartsAt, timeProvider.GetUtcNow()),
            [.. rows.Take(PageSize).Reverse()], rows.Count > PageSize);
    }
}

public sealed record GetDirectChatQuery(Guid ActorId, Guid FriendId, DateTimeOffset? Before);

/// <summary>Arkadaşla konuşma: son 50 mesaj. Arkadaşın değilse 404 <c>friend.not_found</c> (kim olduğu sızmaz).</summary>
public sealed class GetDirectChatHandler(IChatStore chat)
{
    public async Task<ChatThreadResult> HandleAsync(GetDirectChatQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var friend = await chat.GetFriendAsync(query.ActorId, query.FriendId, cancellationToken) ?? throw FriendErrors.NotFriend();
        var rows = await chat.ListDirectAsync(query.ActorId, query.FriendId, query.Before, GetMatchChatHandler.PageSize + 1, cancellationToken);
        return new ChatThreadResult(
            friend.DisplayName, null, friend.Jersey, CanWrite: true, [.. rows.Take(GetMatchChatHandler.PageSize).Reverse()],
            rows.Count > GetMatchChatHandler.PageSize);
    }
}

public sealed record ListConversationsQuery(Guid ActorId);

public sealed class ListConversationsHandler(IChatStore chat, TimeProvider timeProvider)
{
    public Task<IReadOnlyList<ConversationRow>> HandleAsync(ListConversationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return chat.ListConversationsAsync(query.ActorId, timeProvider.GetUtcNow() - ChatPolicy.MatchRetention, cancellationToken);
    }
}

public sealed record CountUnreadMessagesQuery(Guid ActorId);

/// <summary>Zil sekmesindeki rozetin mesaj payı.</summary>
public sealed class CountUnreadMessagesHandler(IChatStore chat, TimeProvider timeProvider)
{
    public Task<int> HandleAsync(CountUnreadMessagesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return chat.CountUnreadAsync(query.ActorId, timeProvider.GetUtcNow() - ChatPolicy.MatchRetention, cancellationToken);
    }
}
