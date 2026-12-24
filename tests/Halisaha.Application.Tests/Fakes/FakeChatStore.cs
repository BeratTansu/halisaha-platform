using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Chat;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Yalnızca DI doğrulaması için (Dilim 32): sohbetin kuralları Domain, süzmesi Api testlerinde.</summary>
internal sealed class FakeChatStore : IChatStore
{
    public Task<MatchChatFacts?> GetMatchAsync(Guid matchId, Guid userId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<ChatFriend?> GetFriendAsync(Guid userId, Guid friendId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public void Add(ChatMessage message) => throw new NotSupportedException();

    public Task<int> CountSentSinceAsync(Guid senderId, DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<ChatMessageRow>> ListMatchAsync(Guid matchId, Guid viewerId, DateTimeOffset? before, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ChatMessageRow>> ListDirectAsync(Guid viewerId, Guid friendId, DateTimeOffset? before, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Guid>> ListMatchAudienceAsync(Guid matchId, Guid actorId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Guid>> MarkMatchReadAsync(Guid matchId, Guid userId, DateTimeOffset upTo, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<bool> MarkDirectReadAsync(Guid userId, Guid friendId, DateTimeOffset upTo, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ConversationRow>> ListConversationsAsync(Guid userId, DateTimeOffset matchesAfter, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<int> CountUnreadAsync(Guid userId, DateTimeOffset matchesAfter, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<DeliveredThread>> MarkDeliveredAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<MessagePlace?> DeleteMineAsync(Guid messageId, Guid senderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<VisibleMessage?> FindVisibleAsync(Guid messageId, Guid viewerId, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<int> DeleteExpiredAsync(DateTimeOffset matchStartedBefore, DateTimeOffset directSentBefore, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
