using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Notifications;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Handler'ın store'a ne sorduğunu kaydeder; cevaplar sabit.</summary>
public sealed class FakeNotificationStore : INotificationStore
{
    public List<NotificationResult> Items { get; } = [];

    public int Unread { get; set; }

    public (Guid Recipient, DateTimeOffset Since, int Limit)? Listed { get; private set; }

    public (Guid Recipient, DateTimeOffset Since)? Counted { get; private set; }

    public (Guid Recipient, DateTimeOffset UpTo, DateTimeOffset ReadAt)? Marked { get; private set; }

    public Task<IReadOnlyList<NotificationResult>> ListAsync(Guid recipientUserId, DateTimeOffset since, int limit, CancellationToken cancellationToken)
    {
        Listed = (recipientUserId, since, limit);
        return Task.FromResult<IReadOnlyList<NotificationResult>>(Items);
    }

    public Task<int> CountUnreadAsync(Guid recipientUserId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        Counted = (recipientUserId, since);
        return Task.FromResult(Unread);
    }

    public Task<int> MarkReadAsync(Guid recipientUserId, DateTimeOffset upTo, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        Marked = (recipientUserId, upTo, readAt);
        return Task.FromResult(0);
    }

    public DateTimeOffset? Cutoff { get; private set; }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        Cutoff = cutoff;
        return Task.FromResult(3);
    }
}
