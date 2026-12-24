using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Venues;

/// <summary>Admin yeni bir saha ekler. <see cref="ActorId"/> token'dan gelir (L2b), istek gövdesinden değil.</summary>
public sealed record CreateVenueCommand(
    Guid ActorId, string Name, string Address, double? Latitude, double? Longitude, int DistrictId) : IVenueDetails
{
    public string? Phone { get; init; }
    public VenueCover? Cover { get; init; }
    public IReadOnlyList<int>? TeamSizes { get; init; }
    public bool? HasShower { get; init; }
    public bool? HasParking { get; init; }

    /// <summary>Saha bir öneriden ekleniyorsa (Dilim 36c): aynı transaction'da öneri onaylanır ve öneren haber alır.</summary>
    public Guid? SuggestionId { get; init; }

    public CreateVenueCommand Normalize() => this with { Name = Name?.Trim() ?? "", Address = Address?.Trim() ?? "" };

    // Kişisel veri yok, ama loglanacaksa okunur kalsın diye alan alan yazılır.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, Name = {Name}, DistrictId = {DistrictId}");
        return true;
    }
}

public sealed class CreateVenueCommandValidator : AbstractValidator<CreateVenueCommand>
{
    public CreateVenueCommandValidator() => Include(new VenueDetailsValidator());
}

public sealed class CreateVenueHandler(
    IValidator<CreateVenueCommand> validator,
    ILocationQueries locations,
    IVenueRepository venues,
    IUnitOfWork unitOfWork,
    IVenueSuggestionStore suggestions,
    IAdminActionLog actions,
    TimeProvider timeProvider,
    ILogger<CreateVenueHandler> logger)
{
    /// <returns>Yeni sahanın Id'si (veritabanı üretir).</returns>
    public async Task<int> HandleAsync(CreateVenueCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        VenueHandlerGuards.EnsureActor(command.ActorId);

        // 1. Normalize, sonra şekil (400).
        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        // 2. İlçe var mı: transaction dışında (Register ile aynı; ilçeler silinmez, yarış yok). Yoksa 400.
        if (!await locations.DistrictExistsAsync(normalized.DistrictId, cancellationToken))
        {
            throw VenueErrors.DistrictNotFound();
        }

        // 3. Domain kuralları (ad, adres, koordinat aralığı) burada; DB'ye gitmeden reddedilir.
        var venue = new Venue(
            normalized.Name, normalized.Address, normalized.Latitude!.Value, normalized.Longitude!.Value, normalized.DistrictId);
        VenueHandlerGuards.EnsureInTurkey(venue);
        VenueHandlerGuards.SetAmenities(venue, normalized);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var now = timeProvider.GetUtcNow();
            var action = AdminActionType.VenueCreated;
            if (normalized.SuggestionId is { } suggestionId)
            {
                var suggestion = await suggestions.GetForUpdateAsync(suggestionId, ct) ?? throw VenueSuggestionErrors.NotFound();
                suggestion.Approve(venue, now);
                action = AdminActionType.SuggestionApproved;
            }

            venues.Add(venue);
            actions.Add(AdminAction.OnVenue(command.ActorId, action, venue, now));
        }, cancellationToken);

        // Admin işlem kaydı (Güvenlik ve KVKK dokümanı): kim, ne, hangi saha. Commit'ten sonra: olmayan bir iş loglanmaz.
        logger.LogInformation("Admin {ActorId} created venue {VenueId}.", command.ActorId, venue.Id);
        return venue.Id;
    }
}
