using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Venues;

/// <summary>
/// Admin sahanın bilgilerini günceller (tam güncelleme: bütün alanlar gönderilir). Aktiflik buradan değişmez; onun
/// için ayrı eylemler var. Eşzamanlı iki düzenlemede son yazan kazanır (tek admin, kabul edilen risk).
/// </summary>
public sealed record UpdateVenueCommand(
    Guid ActorId, int VenueId, string Name, string Address, double? Latitude, double? Longitude, int DistrictId) : IVenueDetails
{
    public UpdateVenueCommand Normalize() => this with { Name = Name?.Trim() ?? "", Address = Address?.Trim() ?? "" };

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, VenueId = {VenueId}, Name = {Name}, DistrictId = {DistrictId}");
        return true;
    }
}

public sealed class UpdateVenueCommandValidator : AbstractValidator<UpdateVenueCommand>
{
    public UpdateVenueCommandValidator() => Include(new VenueDetailsValidator());
}

public sealed class UpdateVenueHandler(
    IValidator<UpdateVenueCommand> validator,
    ILocationQueries locations,
    IVenueRepository venues,
    IUnitOfWork unitOfWork,
    ILogger<UpdateVenueHandler> logger)
{
    public async Task HandleAsync(UpdateVenueCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        VenueHandlerGuards.EnsureActor(command.ActorId);

        // Hata önceliği: önce gövde (400: şekil, ilçe), sonra URL'deki saha (404). MVC de gövdeyi action'dan önce bağlar.
        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        if (!await locations.DistrictExistsAsync(normalized.DistrictId, cancellationToken))
        {
            throw VenueErrors.DistrictNotFound();
        }

        // Saha transaction İÇİNDE yüklenir: UnitOfWork başlarken change tracker'ın boş olmasını ister, ve
        // SetDetails'in değişikliği izlenen entity üzerinden commit'te UPDATE olur.
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var venue = await venues.GetAsync(normalized.VenueId, ct) ?? throw VenueErrors.NotFound();
            venue.SetDetails(
                normalized.Name, normalized.Address, normalized.Latitude!.Value, normalized.Longitude!.Value, normalized.DistrictId);
            VenueHandlerGuards.EnsureInTurkey(venue); // fırlatırsa transaction geri alınır
        }, cancellationToken);

        logger.LogInformation("Admin {ActorId} updated venue {VenueId}.", command.ActorId, command.VenueId);
    }
}
