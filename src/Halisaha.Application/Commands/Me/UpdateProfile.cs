using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Me;

/// <summary>
/// <c>PUT /api/me/profile</c> (Dilim 17, K1): kendi ad, soyad, pozisyon, seviye ve ilçen. Kimin olduğu token'dan
/// (<paramref name="ActorId"/>). E-posta burada değişmez (doğrulamayla birlikte, Dilim 22); telefonun kendi ucu var.
/// Zorunlu sayılar nullable: eksik alan varsayılan değere (0, ilk enum) dönmesin, doğrulama 400 versin.
/// </summary>
public sealed record UpdateProfileCommand(
    Guid ActorId,
    string FirstName,
    string LastName,
    Position? PreferredPosition,
    int? SkillLevel,
    int? PreferredDistrictId)
{
    public UpdateProfileCommand Normalize() => this with
    {
        FirstName = FirstName?.Trim() ?? string.Empty,
        LastName = LastName?.Trim() ?? string.Empty,
    };

    // Ad ve soyad kişi verisi: ToString'de görünmez (log'a kişisel veri yazılmaz).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, FirstName = ***, LastName = ***, PreferredPosition = {PreferredPosition}, ");
        builder.Append($"SkillLevel = {SkillLevel}, PreferredDistrictId = {PreferredDistrictId}");
        return true;
    }
}

/// <summary>
/// Yalnızca şekil; ad kuralları kayıttakiyle aynı sabitlerden (iki yerde iki kural bir gün ayrışır). Seviye aralığı ve
/// pozisyonun geçerliliği domain'in kuralı (<c>PlayerProfile.Update</c>), ilçenin varlığı handler'ın.
/// </summary>
public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.FirstName).NotEmpty().MaximumLength(RegisterCommandValidator.MaxNameLength);
        RuleFor(c => c.LastName).NotEmpty().MaximumLength(RegisterCommandValidator.MaxNameLength);
        RuleFor(c => c.PreferredPosition).NotNull();
        RuleFor(c => c.SkillLevel).NotNull();
        RuleFor(c => c.PreferredDistrictId).NotNull();
    }
}

/// <summary>
/// 204. Sıra: şekil (400) → kim: oyuncu profili (403 <c>profile.required</c>; admin'in yok) → ilçe var mı (400) →
/// transaction: profil (domain kuralları, 400) + ad. İkisi aynı transaction'da: yarısı kaydedilmiş bir profil kalmaz.
/// Kilit yok: profil yalnızca sahibinin değiştirdiği tek satır. Pozisyon değişince elle dizilmiş maçlardaki yer kalır,
/// otomatik dizilenler kendiliğinden yeni pozisyona göre çizilir (K2; diziliş saklanmaz, okurken hesaplanır).
/// </summary>
public sealed class UpdateProfileHandler(
    IValidator<UpdateProfileCommand> validator,
    IUserQueries users,
    ILocationQueries locations,
    IPlayerProfileRepository profiles,
    IAccountStore accounts,
    IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        if (!await users.HasPlayerProfileAsync(normalized.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        if (!await locations.DistrictExistsAsync(normalized.PreferredDistrictId!.Value, cancellationToken))
        {
            throw ProfileErrors.DistrictNotFound();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var profile = await profiles.GetAsync(normalized.ActorId, ct) ?? throw ProfileErrors.Required();
            profile.Update(normalized.PreferredPosition!.Value, normalized.SkillLevel!.Value, normalized.PreferredDistrictId.Value);

            if (!await accounts.UpdateNameAsync(normalized.ActorId, normalized.FirstName, normalized.LastName, ct))
            {
                throw AuthErrors.Unauthenticated();
            }
        }, cancellationToken);
    }
}
