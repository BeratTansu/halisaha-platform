using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Venues;

/// <summary>
/// Sahayı pasife alır ya da yeniden aktifleştirir. Saha silinmez (Karar 5): geçmiş maçlar sahasını göstermeye devam
/// eder. İdempotent: zaten pasif bir sahayı pasife almak hata değildir, istenen son hâl zaten budur.
/// </summary>
public sealed record ChangeVenueStatusCommand(Guid ActorId, int VenueId, bool Active);

public sealed class ChangeVenueStatusHandler(
    IVenueRepository venues,
    IUnitOfWork unitOfWork,
    ILogger<ChangeVenueStatusHandler> logger)
{
    public async Task HandleAsync(ChangeVenueStatusCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        VenueHandlerGuards.EnsureActor(command.ActorId);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var venue = await venues.GetAsync(command.VenueId, ct) ?? throw VenueErrors.NotFound();
            if (command.Active)
            {
                venue.Activate();
            }
            else
            {
                venue.Deactivate();
            }
        }, cancellationToken);

        logger.LogInformation(
            "Admin {ActorId} {Action} venue {VenueId}.", command.ActorId, command.Active ? "activated" : "deactivated", command.VenueId);
    }
}

internal static class VenueHandlerGuards
{
    /// <summary>
    /// Kabaca Türkiye'yi içine alan kutu (Dilim 36a). Sahalar elle giriliyor; "29.03, 40.98" yazılırsa saha Suudi Arabistan'a
    /// düşer, "Yakınımda"da hiç çıkmaz ve kimse fark etmezdi. Domain'de değil: koordinat geçerli, hizmet bölgemiz değil.
    /// </summary>
    public static void EnsureInTurkey(Domain.Entities.Venue venue)
    {
        if (venue.Latitude is < 35.8 or > 42.2 || venue.Longitude is < 25.6 or > 44.9)
        {
            throw VenueErrors.OutsideTurkey();
        }
    }

    // API kimliği token'dan verir; boş Id buraya gelmişse bizim hatamızdır (500), kullanıcı hatası değil.
    public static void EnsureActor(Guid actorId)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }
    }
}
