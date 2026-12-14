using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Admin;

public sealed record LiftSuspensionCommand(Guid AdminId, Guid UserId);

/// <summary>
/// <c>DELETE /api/admin/users/{id}/suspension</c> (D7). Sıra: transaction: profil kilidi (yoksa 404 <c>player.not_found</c>) → açık
/// kayıt → <see cref="SuspensionPolicy.Lift"/> (askıda değilse 409 <c>suspension.not_active</c>). Profil, arkadaşlıklar, geçmiş ve
/// bekleyen istekler kendiliğinden geri gelir: askı hiçbirini silmemişti. İptal edilen maçlar geri gelmez (D2). Oturum açılmaz; kişi
/// yeniden giriş yapar.
/// </summary>
public sealed class LiftSuspensionHandler(
    IPlayerProfileRepository profiles, ISuspensionStore suspensions, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(LiftSuspensionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await profiles.LockAsync(command.UserId, ct) == ProfileLockState.Missing)
            {
                throw PlayerErrors.NotFound();
            }

            var profile = await profiles.GetAsync(command.UserId, ct) ?? throw PlayerErrors.NotFound();
            SuspensionPolicy.Lift(profile, await suspensions.GetActiveAsync(command.UserId, ct), command.AdminId, timeProvider.GetUtcNow());
        }, cancellationToken);
    }
}
