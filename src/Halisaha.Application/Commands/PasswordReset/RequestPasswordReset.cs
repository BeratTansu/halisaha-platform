using FluentValidation;
using Halisaha.Application.Abstractions.Email;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Register;

namespace Halisaha.Application.Commands.PasswordReset;

/// <summary><c>POST /api/auth/password/forgot</c> (Dilim 23a).</summary>
public sealed record RequestPasswordResetCommand(string Email)
{
    public RequestPasswordResetCommand Normalize() => this with { Email = Email?.Trim() ?? string.Empty };
}

/// <summary>Yalnızca şekil (kayıttaki e-posta kuralı). Şekil hatası hesabın varlığı hakkında bir şey söylemez.</summary>
public sealed class RequestPasswordResetCommandValidator : AbstractValidator<RequestPasswordResetCommand>
{
    public RequestPasswordResetCommandValidator()
    {
        RuleFor(c => c.Email)
            .NotEmpty()
            .MaximumLength(RegisterCommandValidator.MaxEmailLength)
            .EmailAddress();
    }
}

/// <summary>
/// Her zaman sessiz biter (uç 202 döner): hesap yoksa da, sıklık sınırına takıldıysa da. Böylece cevap "bu adresle hesap
/// var mı"yı söylemez (Karar 29: kullanıcı numaralandırmaya karşı). Sıra: şekil (400) → adres başına sınır (hesaba
/// bakmadan, ki sınır da bir şey söylemesin) → hesap → token → mail sıraya. Transaction yok: yazılan bir şey yok (token
/// imzalı, saklanmaz).
/// </summary>
public sealed class RequestPasswordResetHandler(
    IValidator<RequestPasswordResetCommand> validator,
    IPasswordResetThrottle throttle,
    IIdentityService identity,
    IUserQueries users,
    IPasswordResetMailer mailer)
{
    public async Task HandleAsync(RequestPasswordResetCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var normalized = command.Normalize();
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        if (!throttle.TryAcquire(normalized.Email.ToUpperInvariant()))
        {
            return;
        }

        // Dilim 26 Parti 2: askıdaki hesaba mail gitmez (parola değişse de giriş açılmaz); cevap yine aynı 202.
        var ticket = await identity.CreatePasswordResetAsync(normalized.Email);
        if (ticket is not null && !await users.IsSuspendedAsync(ticket.UserId, cancellationToken))
        {
            mailer.Send(ticket);
        }
    }
}
