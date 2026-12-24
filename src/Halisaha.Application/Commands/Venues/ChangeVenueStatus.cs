using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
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
    IAdminActionLog actions,
    TimeProvider timeProvider,
    ILogger<ChangeVenueStatusHandler> logger)
{
    public async Task HandleAsync(ChangeVenueStatusCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        VenueHandlerGuards.EnsureActor(command.ActorId);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var venue = await venues.GetAsync(command.VenueId, ct) ?? throw VenueErrors.NotFound();
            if (venue.IsActive == command.Active)
            {
                return; // istenen hâl zaten bu: iş de kaydı da yok
            }

            actions.Add(AdminAction.OnVenue(
                command.ActorId, command.Active ? AdminActionType.VenueReopened : AdminActionType.VenueClosed, venue, timeProvider.GetUtcNow()));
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
    public static void EnsureInTurkey(Venue venue)
    {
        if (venue.Latitude is < 35.8 or > 42.2 || venue.Longitude is < 25.6 or > 44.9)
        {
            throw VenueErrors.OutsideTurkey();
        }
    }

    public static void SetAmenities(Venue venue, IVenueDetails details) =>
        venue.SetAmenities(details.Phone, details.Cover, details.TeamSizes ?? [], details.HasShower, details.HasParking);

    // API kimliği token'dan verir; boş Id buraya gelmişse bizim hatamızdır (500), kullanıcı hatası değil.
    public static void EnsureActor(Guid actorId)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }
    }
}
