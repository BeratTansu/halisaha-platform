using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Venues;

/// <summary>Oyuncu listede olmayan bir sahayı önerir (Dilim 36c).</summary>
public sealed record SuggestVenueCommand(Guid ActorId, string? Name, int DistrictId, string? Note)
{
    // Notu kişi yazar, içinde ne olduğu belli değil: ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, DistrictId = {DistrictId}");
        return true;
    }
}

/// <summary>
/// Sıra: şekil (400) → ilçe (400) → profil kilidi (etkin profil yoksa 403 <c>profile.required</c>) → listede var, zaten önerdin ya da 5
/// önerin bekliyor (409). Profil kilidi: aynı anda gelen iki öneri 5 sınırını birlikte geçemez.
/// </summary>
public sealed class SuggestVenueHandler(
    ILocationQueries locations, IPlayerProfileRepository profiles, IVenueSuggestionStore suggestions, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<Guid> HandleAsync(SuggestVenueCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        VenueHandlerGuards.EnsureActor(command.ActorId);
        var suggestion = new VenueSuggestion(command.ActorId, command.Name ?? "", command.DistrictId, command.Note, timeProvider.GetUtcNow());
        if (!await locations.DistrictExistsAsync(command.DistrictId, cancellationToken))
        {
            throw VenueErrors.DistrictNotFound();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await profiles.LockAsync(command.ActorId, ct) != ProfileLockState.Active)
            {
                throw ProfileErrors.Required();
            }

            if (await suggestions.IsListedAsync(suggestion.DistrictId, suggestion.Name, ct))
            {
                throw VenueSuggestionErrors.AlreadyListed();
            }

            if (await suggestions.HasPendingAsync(command.ActorId, suggestion.DistrictId, suggestion.Name, ct))
            {
                throw VenueSuggestionErrors.AlreadySuggested();
            }

            if (await suggestions.CountPendingOfAsync(command.ActorId, ct) >= VenueSuggestion.MaxPendingPerPlayer)
            {
                throw VenueSuggestionErrors.TooMany();
            }

            suggestions.Add(suggestion);
        }, cancellationToken);
        return suggestion.Id;
    }
}

/// <summary>Öneri sahaya dönüşmedi. Onay ayrı bir komut değil: sahayı öneriden eklemek onaydır (<see cref="CreateVenueCommand"/>).</summary>
public sealed record DeclineVenueSuggestionCommand(Guid AdminId, Guid SuggestionId, VenueSuggestionStatus Reason);

public sealed class DeclineVenueSuggestionHandler(
    IVenueSuggestionStore suggestions, IAdminActionLog actions, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(DeclineVenueSuggestionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        VenueHandlerGuards.EnsureActor(command.AdminId);
        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var suggestion = await suggestions.GetForUpdateAsync(command.SuggestionId, ct) ?? throw VenueSuggestionErrors.NotFound();
            var now = timeProvider.GetUtcNow();
            suggestion.Decline(command.Reason, now);
            actions.Add(AdminAction.OnSuggestion(command.AdminId, suggestion.Name, now));
        }, cancellationToken);
    }
}

/// <summary>Panelin saklama temizliği (Dilim 36): karar verilmiş öneri 180, işlem kaydı 365 gün.</summary>
public sealed class CleanUpAdminDataHandler(IVenueSuggestionStore suggestions, IAdminActionLog actions, TimeProvider timeProvider)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await suggestions.DeleteDecidedBeforeAsync(now - VenueSuggestion.Retention, cancellationToken)
            + await actions.DeleteOlderThanAsync(now - AdminAction.Retention, cancellationToken);
    }
}
