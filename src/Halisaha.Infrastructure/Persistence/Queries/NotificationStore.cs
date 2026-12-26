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
               // Dilim 26: arkadaşlık olaylarının maçı yok (sol birleşim).
               from match in context.Matches.Where(m => m.Id == notification.MatchId).DefaultIfEmpty()
               // Dilim 22: MVP sonucunun aktörü yok (sol birleşim).
               from actor in context.Users.Where(u => u.Id == notification.ActorUserId).DefaultIfEmpty()
               // Karar 42: takım olayının takımı ya da maçınki ("Kartallar maç yapıyor, var mısın?").
               from squad in context.Squads.Where(s => s.Id == notification.SquadId || s.Id == match.SquadId).DefaultIfEmpty()
               // Aynı anda doğan iki bildirim (maç iptali) her okumada aynı sırada.
               orderby notification.CreatedAt descending, notification.Id
               select new NotificationResult(
                   notification.Id,
                   notification.Type,
                   notification.MatchId,
                   // G1: "Ad S."; silinmiş aktör anonim adıyla (Dilim 17), burada ayrıca bir şey yapılmaz.
                   actor != null ? actor.ShortName : null,
                   match != null ? match.StartsAt : (DateTimeOffset?)null,
                   match != null ? match.Venue!.Name : null,
                   notification.CreatedAt,
                   notification.ReadAt != null,
                   // Arkadaşın profiline gitmek için; maç olaylarında aktörün Id'si istemciye çıkmaz (eskisi gibi).
                   notification.MatchId == null && notification.SquadId == null ? notification.ActorUserId : null,
                   squad != null ? squad.Id : null,
                   squad != null ? squad.Name : null))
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
