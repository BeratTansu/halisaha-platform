using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Me;

/// <summary><c>PUT /api/me/jersey</c> (Dilim 29): forma rengin ve numaran. İkisi de boş: formayı kaldır, baş harflere dön.</summary>
public sealed record ChooseJerseyCommand(Guid ActorId, JerseyColor? Color, int? Number);

/// <summary>
/// 204. 400 <c>profile.jersey_incomplete</c> (biri dolu biri boş), <c>profile.invalid_jersey_color</c>,
/// <c>profile.invalid_jersey_number</c>; 403 <c>profile.required</c>. Kilit yok: profil yalnızca sahibinin değiştirdiği tek satır.
/// </summary>
public sealed class ChooseJerseyHandler(IPlayerProfileRepository profiles, IUnitOfWork unitOfWork)
{
    public Task HandleAsync(ChooseJerseyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        // Şekil: veritabanına gitmeden.
        var jersey = (command.Color, command.Number) switch
        {
            (null, null) => null,
            ({ } color, { } number) => new Jersey(color, number),
            _ => throw DomainException.Validation("profile.jersey_incomplete", "Send both the color and the number, or neither."),
        };

        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var profile = await profiles.GetAsync(command.ActorId, ct);
            if (profile is not { IsActive: true })
            {
                throw ProfileErrors.Required();
            }

            profile.WearJersey(jersey);
        }, cancellationToken);
    }
}
