using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.Availability;

/// <summary>
/// <c>POST /api/me/availability/extend</c> (Dilim 27, V3 A "Uzat"): haftalık müsaitliğe yeniden dört hafta. 204. Etkin profil yoksa
/// (admin, silinmiş, askıda) 409 <c>availability.profile_required</c>; satır yoksa ya da süresi dolduysa 404
/// <c>availability.not_found</c>; tek seferlikse 409 <c>availability.not_repeating</c> (domain). Dilim 28: önce profil kilidi, sonra
/// satır. Kilitsizken, aynı anda tek seferliğe çevrilen müsaitlik eski hâliyle okunup 28 gün uzuyordu.
/// </summary>
public sealed class ExtendAvailabilityHandler(
    IPlayerProfileRepository profiles, IAvailabilityRepository availability, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(Guid actorId, CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await profiles.LockAsync(actorId, ct) != ProfileLockState.Active)
            {
                throw AvailabilityErrors.ProfileRequired();
            }

            var now = timeProvider.GetUtcNow();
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
/// yoksa da 204 (istenen durum zaten bu). Kilit yok: hiçbir şey okuyup karar vermez, tek DELETE.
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
