using System.Text;
using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.Me;

/// <summary>
/// <c>POST /api/auth/password</c> (Dilim 17, K5). <paramref name="RefreshToken"/> bu cihazın oturum çerezi: o oturum açık
/// kalır, kullanıcının diğer bütün oturumları kapanır. Çerez yoksa hepsi kapanır.
/// </summary>
public sealed record ChangePasswordCommand(Guid ActorId, string CurrentPassword, string NewPassword, string? RefreshToken)
{
    public ChangePasswordCommand Normalize() => this with
    {
        CurrentPassword = CurrentPassword ?? string.Empty,
        NewPassword = NewPassword ?? string.Empty,
    };

    // Parolalar ve token hiçbir zaman ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, CurrentPassword = ***, NewPassword = ***, RefreshToken = ***");
        return true;
    }
}

/// <summary>
/// Yalnızca şekil. Parola politikası (uzunluk, rakam, küçük harf) tek yerde, Identity ayarlarında (kayıttaki gibi);
/// burada yalnızca "gönderildi mi" ve "yenisi eskisinden farklı mı".
/// </summary>
public sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;

        RuleFor(c => c.CurrentPassword).NotEmpty();
        RuleFor(c => c.NewPassword)
            .NotEmpty()
            .NotEqual(c => c.CurrentPassword)
            .WithMessage("The new password must be different from the current one.");
    }
}

/// <summary>
/// 204. Sıra: şekil (400) → mevcut parola, transaction DIŞINDA (login'in sayacı: yanlışsa 400 <c>auth.wrong_password</c>
/// ve sayaç artar, kilitliyse 429 <c>auth.locked_out</c>; rollback sayacı silmesin) → transaction: parola değişir +
/// diğer oturumlar kapanır. İkisi birlikte: "parola değişti ama çalınan oturum açık" ya da tersi kalmaz. Diğer
/// cihazlardaki access token'lar en fazla 15 dk daha geçerli (logout'taki kabul edilen risk).
/// </summary>
public sealed class ChangePasswordHandler(
    IValidator<ChangePasswordCommand> validator,
    IIdentityService identity,
    IRefreshTokenStore sessions,
    IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(ChangePasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        var check = await identity.VerifyPasswordAsync(normalized.ActorId, normalized.CurrentPassword)
            ?? throw AuthErrors.Unauthenticated();
        switch (check.Status)
        {
            case CredentialVerificationStatus.Succeeded:
                break;
            case CredentialVerificationStatus.LockedOut:
                throw AuthErrors.LockedOut();
            case CredentialVerificationStatus.InvalidCredentials:
                throw AuthErrors.WrongPassword();
            default:
                throw new InvalidOperationException($"Unknown verification status '{check.Status}'.");
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var result = await identity.ChangePasswordAsync(normalized.ActorId, normalized.CurrentPassword, normalized.NewPassword);
            switch (result.Status)
            {
                case PasswordChangeStatus.Succeeded:
                    break;
                case PasswordChangeStatus.WrongPassword:
                    throw AuthErrors.WrongPassword();
                case PasswordChangeStatus.Rejected:
                    // Kayıttaki gibi: Identity'nin reddi validator'ınkiyle aynı biçimde, yeni parola alanında.
                    throw new ValidationException(result.Errors.Select(message =>
                        new ValidationFailure(nameof(ChangePasswordCommand.NewPassword), message)));
                default:
                    throw new InvalidOperationException($"Unknown password change status '{result.Status}'.");
            }

            await sessions.EndOtherSessionsAsync(normalized.ActorId, normalized.RefreshToken, ct);
        }, cancellationToken);
    }
}
