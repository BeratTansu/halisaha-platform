using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.Availability;

/// <summary>
/// <c>POST /api/me/availability/extend</c> (Dilim 27, V3 A "Uzat"): haftalık müsaitliğe yeniden dört hafta. 204. Yoksa ya da süresi
/// dolduysa 404 <c>availability.not_found</c>; tek seferlikse 409 <c>availability.not_repeating</c> (domain).
/// </summary>
public sealed class ExtendAvailabilityHandler(IAvailabilityRepository availability, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(Guid actorId, CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }

        var now = timeProvider.GetUtcNow();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var row = await availability.GetAsync(actorId, ct);
            if (row is null || !row.IsActive(now))
            {
                throw AvailabilityErrors.NotFound();
            }

            row.Extend(now);
        }, cancellationToken);
    }
}

/// <summary>
/// <c>DELETE /api/me/availability</c> (Dilim 27, "Müsait değilim"): satır hemen silinir, bütün günler kapanır (D10). 204; satır
/// yoksa da 204 (istenen durum zaten bu).
/// </summary>
public sealed class ClearAvailabilityHandler(IAvailabilityRepository availability)
{
    public async Task HandleAsync(Guid actorId, CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }

        await availability.DeleteAsync(actorId, cancellationToken);
    }
}
