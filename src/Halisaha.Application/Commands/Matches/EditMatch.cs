using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Matches;

/// <summary>Organizatör maçı düzenler (Dilim 38), tam güncelleme: gönderilmeyen açıklama ve ücret boşalır.</summary>
public sealed record EditMatchCommand(
    Guid ActorId, Guid MatchId, int VenueId, DateTimeOffset? StartsAt, string? Description, int? PricePerPlayer,
    Domain.Enums.Tempo? Tempo = null)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, MatchId = {MatchId}, VenueId = {VenueId}, StartsAt = {StartsAt:O}, Description = ***");
        return true;
    }
}

public sealed class EditMatchCommandValidator : AbstractValidator<EditMatchCommand>
{
    public EditMatchCommandValidator()
    {
        RuleFor(c => c.StartsAt).NotNull();
        RuleFor(c => c.Description).MaximumLength(MatchRules.MaxDescriptionLength);
    }
}

/// <summary>
/// Sıra: şekil (400) → kilit + maç (404) → organizatör mü (403) → açık ve başlamamış mı (409) → saha değiştiyse var mı (400), açık mı (409)
/// → <c>Match.Edit</c>. Sahası sonradan kapanan maçın saati sahaya dokunmadan değişebilir.
/// </summary>
public sealed class EditMatchHandler(
    IValidator<EditMatchCommand> validator,
    IVenueQueries venues,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ISquadRepository squads)
{
    public async Task HandleAsync(EditMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await validator.ValidateAndThrowAsync(command, cancellationToken);
        await LockedMatch.RunAsync(matches, unitOfWork, command.ActorId, command.MatchId, cancellationToken, async (match, ct) =>
        {
            var now = timeProvider.GetUtcNow();
            match.EnsureCanEdit(command.ActorId, now);
            if (command.VenueId != match.VenueId)
            {
                var venue = await venues.GetAsync(command.VenueId, ct) ?? throw MatchCreationErrors.VenueNotFound();
                if (!venue.IsActive)
                {
                    throw MatchCreationErrors.VenueInactive();
                }
            }

            // Karar 42: takım maçında "varım" diyenler de eski saate göre söz vermişti; takımın öteki maçına da 2 saatten yakın olamaz.
            var waiting = await requests.GetPendingPlayerIdsAsync(command.MatchId, ct);
            if (match.SquadId is { } squadId)
            {
                waiting = [.. waiting.Union(await squads.ListComingAsync(match.Id, ct))];
                if (command.StartsAt!.Value != match.StartsAt
                    && await squads.HasMatchNearAsync(squadId, command.StartsAt.Value, SquadRosters.MinGap, match.Id, ct))
                {
                    throw Domain.Errors.SquadErrors.MatchTooClose();
                }
            }

            match.Edit(
                command.ActorId, command.VenueId, command.StartsAt!.Value, command.Description, command.PricePerPlayer, waiting, now, command.Tempo);
        });
    }
}
