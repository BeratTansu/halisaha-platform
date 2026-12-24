using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Commands.Me;

/// <summary>
/// <c>PUT /api/me/profile</c> (Dilim 17, K1): kendi ad, soyad, hatların (Dilim 22: birinci hat, taraf, isteğe bağlı ikinci hat)
/// ve ilçen. Seviye yok: profil sorularından hesaplanır (<c>PUT /api/me/assessment</c>). Kimin olduğu token'dan
/// (<paramref name="ActorId"/>). Dilim 22: <paramref name="ShowMatchRecord"/> kadroda maç ve MVP sayısı; gelmezse değişmez.
/// E-posta burada değişmez (doğrulamayla birlikte, Dilim 22); telefonun kendi ucu var.
/// Zorunlu sayılar nullable: eksik alan varsayılan değere (0, ilk enum) dönmesin, doğrulama 400 versin.
/// </summary>
public sealed record UpdateProfileCommand(
    Guid ActorId,
    string FirstName,
    string LastName,
    Position? PreferredPosition,
    PlayingSide? Side,
    Position? SecondaryPosition,
    int? PreferredDistrictId,
    bool? ShowMatchRecord = null,
    bool? ShowProfileToFriends = null,
    bool? ReadReceipts = null)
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
        builder.Append($"Side = {Side}, SecondaryPosition = {SecondaryPosition}, PreferredDistrictId = {PreferredDistrictId}");
        return true;
    }
}

/// <summary>
/// Yalnızca şekil; ad kuralları kayıttakiyle aynı sabitlerden (iki yerde iki kural bir gün ayrışır). Hatların geçerliliği
/// (ikinci hat birinciden farklı) domain'in kuralı (<c>PlayerProfile.Update</c>), ilçenin varlığı handler'ın. İkinci hat
/// isteğe bağlı: gelmezse yok demektir.
/// </summary>
public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.FirstName).NotEmpty().MaximumLength(RegisterCommandValidator.MaxNameLength);
        RuleFor(c => c.LastName).NotEmpty().MaximumLength(RegisterCommandValidator.MaxNameLength);
        RuleFor(c => c.PreferredPosition).NotNull();
        RuleFor(c => c.Side).NotNull();
        RuleFor(c => c.PreferredDistrictId).NotNull();
    }
}

/// <summary>
/// 204. Sıra: şekil (400) → kim: oyuncu profili (403 <c>profile.required</c>; admin'in yok) → ilçe var mı (400) →
/// transaction: profil (domain kuralları, 400) + ad. İkisi aynı transaction'da: yarısı kaydedilmiş bir profil kalmaz.
/// Kilit yok: profil yalnızca sahibinin değiştirdiği tek satır. Birinci hat değişince seviye aynı cevaplardan yeniden
/// hesaplanır (Dilim 22, domain'de). Pozisyon değişince elle dizilmiş maçlardaki yer kalır,
/// otomatik dizilenler kendiliğinden yeni pozisyona göre çizilir (K2; diziliş saklanmaz, okurken hesaplanır).
/// </summary>
public sealed class UpdateProfileHandler(
    IValidator<UpdateProfileCommand> validator,
    IUserQueries users,
    ILocationQueries locations,
    IPlayerProfileRepository profiles,
    IAccountStore accounts,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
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
            profile.Update(
                normalized.PreferredPosition!.Value, normalized.Side!.Value, normalized.SecondaryPosition, normalized.PreferredDistrictId.Value);
            if (normalized.ShowMatchRecord is { } show)
            {
                profile.SetMatchRecordVisibility(show);
            }

            // Dilim 26: profilim arkadaşlarıma görünsün mü; gelmezse değişmez.
            if (normalized.ShowProfileToFriends is { } showToFriends)
            {
                profile.SetProfileVisibility(showToFriends);
            }

            // Dilim 33: sohbette "görüldü" bilgisi, karşılıklı; gelmezse değişmez.
            if (normalized.ReadReceipts is { } receipts)
            {
                profile.SetReadReceipts(receipts, timeProvider.GetUtcNow());
            }

            if (!await accounts.UpdateNameAsync(normalized.ActorId, normalized.FirstName, normalized.LastName, ct))
            {
                throw AuthErrors.Unauthenticated();
            }
        }, cancellationToken);
    }
}
