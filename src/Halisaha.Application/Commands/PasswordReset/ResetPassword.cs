using System.Text;
using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.PasswordReset;

/// <summary><c>POST /api/auth/password/reset</c> (Dilim 23a): maildeki bağlantının kullanıcısı ve token'ı, yeni parola.</summary>
public sealed record ResetPasswordCommand(Guid UserId, string Token, string NewPassword)
{
    public ResetPasswordCommand Normalize() => this with
    {
        Token = Token?.Trim() ?? string.Empty,
        NewPassword = NewPassword ?? string.Empty,
    };

    // Token ve parola hiçbir zaman ToString'de görünmez.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, Token = ***, NewPassword = ***");
        return true;
    }
}

/// <summary>Yalnızca şekil. Parola politikası tek yerde, Identity ayarlarında (kayıttaki gibi).</summary>
public sealed class ResetPasswordCommandValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordCommandValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.Token).NotEmpty();
        RuleFor(c => c.NewPassword).NotEmpty();
    }
}

/// <summary>
/// 204. Sıra: şekil (400) → transaction: yeni parola (token geçersizse 400 <c>auth.invalid_reset_token</c>, parola zayıfsa
/// 400 <c>newPassword</c> alanında; ikisinde de hiçbir şey değişmez) + kullanıcının BÜTÜN oturumları kapanır (Karar 29:
/// parolasını sıfırlayan biri büyük olasılıkla hesabının başkasında olmasından korkuyor; bu cihazda da açık oturum yok).
/// İkisi aynı transaction'da: "parola değişti ama çalınan oturum açık" kalmaz. Diğer cihazlardaki access token'lar en fazla
/// 15 dk daha geçerli (logout'taki kabul edilen risk).
/// </summary>
public sealed class ResetPasswordHandler(
    IValidator<ResetPasswordCommand> validator,
    IIdentityService identity,
    IRefreshTokenStore sessions,
    IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var result = await identity.ResetPasswordAsync(normalized.UserId, normalized.Token, normalized.NewPassword);
            switch (result.Status)
            {
                case PasswordResetStatus.Succeeded:
                    break;
                case PasswordResetStatus.InvalidToken:
                    throw AuthErrors.InvalidResetToken();
                case PasswordResetStatus.Rejected:
                    throw new ValidationException(result.Errors.Select(message =>
                        new ValidationFailure(nameof(ResetPasswordCommand.NewPassword), message)));
                default:
                    throw new InvalidOperationException($"Unknown password reset status '{result.Status}'.");
            }

            await sessions.EndAllSessionsAsync(normalized.UserId, ct);
        }, cancellationToken);
    }
}
