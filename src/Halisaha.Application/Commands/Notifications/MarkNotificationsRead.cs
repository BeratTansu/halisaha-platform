using Halisaha.Application.Abstractions.Persistence;

namespace Halisaha.Application.Commands.Notifications;

/// <summary>
/// "Gördüm" (21-5 A): alıcının <see cref="UpTo"/> ve öncesindeki bildirimleri okundu olur. İstemci listede gösterdiği en yeni
/// bildirimin zamanını gönderir; boşsa şu an.
/// </summary>
public sealed record MarkNotificationsReadCommand(Guid ActorId, DateTimeOffset? UpTo);

/// <summary>
/// Tek UPDATE, transaction gerekmez. <see cref="MarkNotificationsReadCommand.UpTo"/> şu andan ileri olamaz: listeyi açan,
/// henüz görmediği (sonradan gelecek) bildirimleri okumuş sayılmasın. Yalnızca kendi satırları; başkasınınkine dokunmak
/// mümkün değil, çünkü filtre alıcıdır, Id değil. Tekrar çağrılabilir.
/// </summary>
public sealed class MarkNotificationsReadHandler(INotificationStore notifications, TimeProvider timeProvider)
{
    public Task HandleAsync(MarkNotificationsReadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        var now = timeProvider.GetUtcNow();
        var upTo = command.UpTo is { } given && given < now ? given : now;
        return notifications.MarkReadAsync(command.ActorId, upTo, now, cancellationToken);
    }
}
