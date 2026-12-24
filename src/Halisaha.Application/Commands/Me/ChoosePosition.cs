using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Me;

/// <summary><c>PUT /api/me/position</c> (Dilim 37): kısa kayıtta sorulmayan pozisyon.</summary>
public sealed record ChoosePositionCommand(Guid ActorId, Position Position);

/// <summary>204. 400 <c>profile.invalid_position</c>; 403 <c>profile.required</c>. Kilit yok: tek satır, yalnızca sahibi değiştirir.</summary>
public sealed class ChoosePositionHandler(IPlayerProfileRepository profiles, IUnitOfWork unitOfWork)
{
    public Task HandleAsync(ChoosePositionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await profiles.GetAsync(command.ActorId, ct) is not { IsActive: true } profile)
            {
                throw ProfileErrors.Required();
            }

            profile.ChoosePosition(command.Position);
        }, cancellationToken);
    }
}
