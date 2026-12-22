using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Listings;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Availability;

/// <summary>
/// <c>PUT /api/me/availability</c> (Dilim 27, V1 A): "Müsait ol" formu. Günler önümüzdeki yedi günden tarih; dilimler ve
/// pozisyonlar tek tek (ya da <c>Any</c>); ilçeler 1–3, profil ilinden. Kimin olduğu token'dan. Zorunlu alanlar nullable: eksik
/// alan varsayılan değere dönmesin, doğrulama 400 versin.
/// </summary>
public sealed record SetAvailabilityCommand(
    Guid ActorId,
    IReadOnlyList<DateOnly>? Days,
    IReadOnlyList<AvailabilitySlots>? Slots,
    IReadOnlyList<PositionSet>? Positions,
    IReadOnlyList<int>? DistrictIds,
    AvailabilityVisibility? Visibility,
    bool? Repeats)
{
    // Konum ve zaman kişisel veri: log'a yalnızca sayılar.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, Days = {Days?.Count}, Districts = {DistrictIds?.Count}, Repeats = {Repeats}");
        return true;
    }
}

/// <summary>Yalnızca şekil. Tarihin aralığı (bugüne göre) ve ilçenin ili veritabanı ya da saat ister: handler'da, aynı 400.</summary>
public sealed class SetAvailabilityCommandValidator : AbstractValidator<SetAvailabilityCommand>
{
    public SetAvailabilityCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.Days).NotEmpty().Must(d => d!.Count <= AvailabilityWindow.DaysAhead)
            .WithMessage($"Choose at most {AvailabilityWindow.DaysAhead} days.");
        RuleFor(c => c.Slots).NotEmpty().Must(s => s!.All(One<AvailabilitySlots>))
            .WithMessage("Slots must be Day, Evening, Night or Any.");
        RuleFor(c => c.Positions).NotEmpty().Must(p => p!.All(One<PositionSet>))
            .WithMessage("Positions must be Goalkeeper, Defender, Midfielder, Forward or Any.");
        RuleFor(c => c.DistrictIds).NotEmpty()
            .Must(d => d!.Count <= AvailabilityWindow.MaxDistricts && d.Distinct().Count() == d.Count)
            .WithMessage($"Choose one to {AvailabilityWindow.MaxDistricts} different districts.");
        RuleFor(c => c.Visibility).NotNull().IsInEnum();
        RuleFor(c => c.Repeats).NotNull();
    }

    /// <summary>Tek bir tanımlı değer (bir bit ya da <c>Any</c>); birleşik ya da tanımsız sayı değil.</summary>
    private static bool One<T>(T value) where T : struct, Enum =>
        Enum.IsDefined(value) && Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture) != 0;
}

/// <summary>
/// 204. Sıra: şekil (400) → kim: aktif oyuncu profili (409 <c>availability.profile_required</c>) → günler bugünden itibaren yedi
/// gün içinde mi, Türkiye saatiyle (400) → ilçeler var mı ve profil ilinde mi (400) → transaction: profil kilidi (ilk okuma;
/// bu arada silindiyse ya da askıya alındıysa yine 409) → satır varsa yerine yaz, yoksa ekle. Dilim 28: kilit olmadan, hesap
/// silinirken gelen kayıt silinmiş hesaba müsaitlik yazıyordu. Kilit hesap silme, askı ve "Uzat" ile aynı.
/// </summary>
public sealed class SetAvailabilityHandler(
    IValidator<SetAvailabilityCommand> validator,
    IUserQueries users,
    ILocationQueries locations,
    IPlayerProfileRepository profiles,
    IAvailabilityRepository availability,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(SetAvailabilityCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        await validator.ValidateAndThrowAsync(command, cancellationToken);

        if (!await users.HasPlayerProfileAsync(command.ActorId, cancellationToken)
            || await users.GetPreferredDistrictIdAsync(command.ActorId, cancellationToken) is not { } homeDistrictId)
        {
            throw AvailabilityErrors.ProfileRequired();
        }

        var now = timeProvider.GetUtcNow();
        var today = AvailabilityClock.Today(now);
        if (command.Days!.Any(d => d < today || d >= today.AddDays(AvailabilityWindow.DaysAhead)))
        {
            throw Invalid(nameof(SetAvailabilityCommand.Days), "Days must be today or within the next six days.");
        }

        var districtIds = command.DistrictIds!.Append(homeDistrictId).Distinct().ToList();
        var known = (await locations.GetDistrictsAsync(districtIds, cancellationToken)).ToDictionary(d => d.Id, d => d.ProvinceId);
        var homeProvince = known.GetValueOrDefault(homeDistrictId);
        if (command.DistrictIds!.Any(id => !known.TryGetValue(id, out var province) || province != homeProvince))
        {
            throw Invalid(nameof(SetAvailabilityCommand.DistrictIds), "Districts must exist and be in your province.");
        }

        var choice = new AvailabilityChoice(
            command.Days!,
            command.Slots!.Aggregate(AvailabilitySlots.None, (all, s) => all | s),
            command.Positions!.Aggregate(PositionSet.None, (all, p) => all | p),
            command.DistrictIds!,
            command.Visibility!.Value,
            command.Repeats!.Value);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (await profiles.LockAsync(command.ActorId, ct) != ProfileLockState.Active)
            {
                throw AvailabilityErrors.ProfileRequired();
            }

            var row = await availability.GetAsync(command.ActorId, ct);
            if (row is null)
            {
                availability.Add(new PlayerAvailability(command.ActorId, choice, today, AvailabilityClock.Zone, now));
            }
            else
            {
                row.Replace(choice, today, AvailabilityClock.Zone, now);
            }
        }, cancellationToken);
    }

    private static ValidationException Invalid(string field, string message) =>
        new([new ValidationFailure(char.ToLowerInvariant(field[0]) + field[1..], message)]);
}

/// <summary>Müsaitliğin saati: Türkiye (maçların ve ilanların saatiyle aynı bölge).</summary>
public static class AvailabilityClock
{
    public static TimeZoneInfo Zone => ListingPipeline.Zone;

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
}
