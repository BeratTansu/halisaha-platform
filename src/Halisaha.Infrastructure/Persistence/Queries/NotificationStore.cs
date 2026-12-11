using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <inheritdoc cref="INotificationStore"/>
internal sealed class NotificationStore(HalisahaDbContext context) : INotificationStore
{
    public async Task<IReadOnlyList<NotificationResult>> ListAsync(
        Guid recipientUserId, DateTimeOffset since, int limit, CancellationToken cancellationToken) =>
        await (from notification in context.Notifications
               where notification.RecipientUserId == recipientUserId && notification.CreatedAt >= since
               join match in context.Matches on notification.MatchId equals match.Id
               // Dilim 22: MVP sonucunun aktörü yok (sol birleşim).
               from actor in context.Users.Where(u => u.Id == notification.ActorUserId).DefaultIfEmpty()
               // Aynı anda doğan iki bildirim (maç iptali) her okumada aynı sırada.
               orderby notification.CreatedAt descending, notification.Id
               select new NotificationResult(
                   notification.Id,
                   notification.Type,
                   match.Id,
                   // G1: "Ad S."; silinmiş aktör anonim adıyla (Dilim 17), burada ayrıca bir şey yapılmaz.
                   actor != null ? actor.ShortName : null,
                   match.StartsAt,
                   match.Venue!.Name,
                   notification.CreatedAt,
                   notification.ReadAt != null))
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<int> CountUnreadAsync(Guid recipientUserId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.Notifications
            .CountAsync(n => n.RecipientUserId == recipientUserId && n.CreatedAt >= since && n.ReadAt == null, cancellationToken);

    public Task<int> MarkReadAsync(Guid recipientUserId, DateTimeOffset upTo, DateTimeOffset readAt, CancellationToken cancellationToken) =>
        context.Notifications
            .Where(n => n.RecipientUserId == recipientUserId && n.CreatedAt <= upTo && n.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(n => n.ReadAt, readAt), cancellationToken);

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        context.Notifications
            .Where(n => n.CreatedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
}
