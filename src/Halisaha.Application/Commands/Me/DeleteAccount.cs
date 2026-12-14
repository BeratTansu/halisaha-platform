using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Me;

/// <summary><c>POST /api/me/deletion</c> (Dilim 17, K6–K10): parolayla onaylanan hesap silme (anonimleştirme).</summary>
public sealed record DeleteAccountCommand(Guid ActorId, string Password)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, Password = ***");
        return true;
    }
}

public sealed class DeleteAccountCommandValidator : AbstractValidator<DeleteAccountCommand>
{
    public DeleteAccountCommandValidator() => RuleFor(c => c.Password).NotEmpty();
}

/// <summary>
/// 204. Sıra: şekil (400) → kim: silinmemiş oyuncu profili (403 <c>profile.required</c>; admin kendini silemez, son admin
/// kilitlenmesin) → parola, transaction DIŞINDA (login'in sayacı; 400 <c>auth.wrong_password</c>, 429
/// <c>auth.locked_out</c>) → önizleme (hangi maçlar) → transaction: profil kilitlenir (ilk okuma; Parti 2), maçlar Id sırasıyla kilitlenir, bekleyen
/// istekler okunur, <see cref="AccountDeletion"/> kuralları (geri çek, reddet, iptal, ayrıl), profil silinmiş işaretlenir,
/// kişi verisi temizlenir, bütün oturumlar kapanır. Hepsi ya birlikte olur ya hiçbiri: yarısı silinmiş hesap kalmaz.
/// Elde kalan access token en çok 15 dk geçerli; profil gerektiren her işlem "silinmemiş profil" sorar (kabul edilen risk).
/// </summary>
public sealed class DeleteAccountHandler(
    IValidator<DeleteAccountCommand> validator,
    IUserQueries users,
    IIdentityService identity,
    IAccountDeletionQueries deletions,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IPlayerProfileRepository profiles,
    IAccountStore accounts,
    IRefreshTokenStore sessions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(DeleteAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        var normalized = command with { Password = command.Password ?? string.Empty };
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        if (!await users.HasPlayerProfileAsync(normalized.ActorId, cancellationToken))
        {
            throw ProfileErrors.Required();
        }

        var check = await identity.VerifyPasswordAsync(normalized.ActorId, normalized.Password) ?? throw AuthErrors.Unauthenticated();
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

        var now = timeProvider.GetUtcNow();
        var plan = await deletions.GetPreviewAsync(normalized.ActorId, now, cancellationToken);

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Dilim 26 Parti 2: önce profil, sonra maçlar (askıya alma ve engel ile aynı kilit sırası). Bu arada askıya alındıysa
            // ya da başka bir sekmede silindiyse profil artık etkin değil: 403, hiçbir şey değişmez.
            if (await profiles.LockAsync(normalized.ActorId, ct) != ProfileLockState.Active)
            {
                throw ProfileErrors.Required();
            }

            var locked = await matches.GetManyForUpdateAsync(plan.MatchIdsToLock, ct);
            var pending = await requests.GetPendingOfPlayerAsync(normalized.ActorId, plan.MatchIdsToLock, ct);
            AccountDeletion.Apply(normalized.ActorId, locked, pending, now);

            var profile = await profiles.GetAsync(normalized.ActorId, ct) ?? throw ProfileErrors.Required();
            profile.MarkDeleted(now);

            if (!await accounts.AnonymizeAsync(normalized.ActorId, ct))
            {
                throw AuthErrors.Unauthenticated();
            }

            await sessions.EndAllSessionsAsync(normalized.ActorId, ct);
        }, cancellationToken);
    }
}
