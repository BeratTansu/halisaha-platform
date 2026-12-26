using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Abstractions.Phones;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Chat;
using Halisaha.Application.Queries.Notifications;
using Halisaha.Domain.Common;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Phones;

public static class PhoneLimits
{
    /// <summary>32 rastgele baytın Base64Url hâli.</summary>
    public const int KeyLength = 43;

    public const int MaxAddressLength = 1024;

    public const int MaxAlerts = 20;

    /// <summary>Telefon günlerce kapalı kaldıysa açılınca eski bildirimler yağmasın; hepsi zilde zaten duruyor.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);
}

/// <summary>400 <c>phone.invalid</c>; 401 <c>auth.refresh_invalid</c> oturum bitmiş; 503 <c>phone.alerts_unavailable</c> sunucuda Firebase ayarı yok.</summary>
public sealed class RegisterPhoneHandler(IPhoneDevices phones, IPhoneSignals signals, IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(PhoneRegistration command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrWhiteSpace(command.Address) || command.Address.Length > PhoneLimits.MaxAddressLength || command.Key.Length != PhoneLimits.KeyLength)
        {
            throw DomainException.Validation("phone.invalid", "The phone's address or key is missing or has the wrong length.");
        }

        // Kapalıyken adres saklanmaz: kullanılmayacak kişisel veri toplanmaz.
        if (!signals.Enabled)
        {
            throw DomainException.Unavailable("phone.alerts_unavailable", "Phone alerts are not available right now.");
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!await phones.RegisterAsync(command, ct))
            {
                throw AuthErrors.RefreshInvalid();
            }
        }, cancellationToken);
    }
}

public sealed record ReadPhoneAlertsQuery(string Key, DateTimeOffset? Since);

/// <param name="Now">Sunucunun saati: telefon bir sonraki okumayı buradan başlatır, kendi saatine güvenmez.</param>
public sealed record PhoneAlertsResult(DateTimeOffset Now, IReadOnlyList<NotificationResult> Notifications, IReadOnlyList<ConversationRow> Chats);

/// <summary>
/// Sinyali alan telefonun okuduğu: <c>Since</c>'ten yeni, okunmamış bildirimler ve son sözü başkasının olduğu sohbetler. Hiçbir şey yazmaz ve
/// okundu saymaz. 401 <c>phone.unknown</c>: oturum bitmiş, telefon anahtarını siler.
/// </summary>
public sealed class ReadPhoneAlertsHandler(IPhoneDevices phones, INotificationStore notifications, IChatStore chat, TimeProvider timeProvider)
{
    public async Task<PhoneAlertsResult> HandleAsync(ReadPhoneAlertsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var userId = await phones.FindOwnerAsync(query.Key, cancellationToken)
            ?? throw DomainException.Unauthenticated("phone.unknown", "This phone's session has ended.");
        var now = timeProvider.GetUtcNow();
        var oldest = now - PhoneLimits.MaxAge;
        var since = query.Since is { } asked && asked > oldest ? asked.ToUniversalTime() : oldest;

        var events = await notifications.ListAsync(userId, since, PhoneLimits.MaxAlerts, cancellationToken);
        var chats = await chat.ListConversationsAsync(userId, now - ChatPolicy.MatchRetention, cancellationToken);
        return new PhoneAlertsResult(
            now,
            [.. events.Where(e => !e.IsRead)],
            [.. chats.Where(c => c is { Unread: > 0, LastIsMine: false, LastIsDeleted: false } && c.LastAt >= since).Take(PhoneLimits.MaxAlerts)]);
    }
}
