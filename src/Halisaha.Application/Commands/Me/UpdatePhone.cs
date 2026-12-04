using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.Me;

/// <summary>
/// <c>PUT /api/me/phone</c> (Dilim 14, G2): kendi telefonun ve kadroda gösterilip gösterilmeyeceği. Kimin olduğu token'dan
/// (<paramref name="ActorId"/>); başkasının telefonu değiştirilemez, adreste kimlik yok. Boş ya da yalnızca boşluk numara =
/// numarayı silmek.
/// </summary>
public sealed record UpdatePhoneCommand(Guid ActorId, string? PhoneNumber, bool? ShowOnRoster)
{
    public UpdatePhoneCommand Normalize() => this with
    {
        PhoneNumber = string.IsNullOrWhiteSpace(PhoneNumber) ? null : PhoneNumber.Trim(),
    };

    // Kişisel veri ToString'de görünmez (log'a kişisel veri yazılmaz).
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, HasPhoneNumber = {PhoneNumber is not null}, ShowOnRoster = {ShowOnRoster}");
        return true;
    }
}

/// <summary>Normalize edilmiş command üzerinde çalışır. Numara kuralı kayıttakiyle aynı sabitlerden.</summary>
public sealed class UpdatePhoneCommandValidator : AbstractValidator<UpdatePhoneCommand>
{
    public UpdatePhoneCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.PhoneNumber)
            .MaximumLength(RegisterCommandValidator.MaxPhoneNumberLength)
            .Matches(RegisterCommandValidator.PhoneNumberPattern)
            .When(c => c.PhoneNumber is not null);

        // Alan zorunlu: gönderilmemiş bir anahtar sessizce "kapalı" sayılırsa istemcinin hatası gizlenirdi.
        RuleFor(c => c.ShowOnRoster).NotNull();

        // Numarasız "göster" anlamsız ve çelişkili bir kayıt olurdu; numara silinirken istemci anahtarı da kapatır.
        RuleFor(c => c.ShowOnRoster)
            .Must(show => show != true)
            .When(c => c.PhoneNumber is null)
            .WithMessage("A phone number is required to show it on rosters.");
    }
}

/// <summary>204. 400 şekil; 401 token'ın sahibi yok (GET /api/me ile aynı sözleşme). Kilit yok: tek satır, tek komut.</summary>
public sealed class UpdatePhoneHandler(IValidator<UpdatePhoneCommand> validator, IContactSettingsStore store)
{
    public async Task HandleAsync(UpdatePhoneCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        var updated = await store.UpdatePhoneAsync(normalized.ActorId, normalized.PhoneNumber, normalized.ShowOnRoster!.Value, cancellationToken);
        if (!updated)
        {
            throw AuthErrors.Unauthenticated();
        }
    }
}
