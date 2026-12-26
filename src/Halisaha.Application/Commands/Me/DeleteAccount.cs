using System.Text;
using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Me;

/// <summary><c>POST /api/me/deletion</c> (Dilim 17, K6–K10): parolayla onaylanan hesap silme (anonimleştirme).</summary>
/// <param name="Email">Dilim 37: parolası olmayan (yalnızca Google) hesapta onay, hesabın e-postasını yazmak.</param>
public sealed record DeleteAccountCommand(Guid ActorId, string Password, string? Email = null)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, Password = ***");
        return true;
    }
}

public sealed class DeleteAccountCommandValidator : AbstractValidator<DeleteAccountCommand>
{
    public DeleteAccountCommandValidator() => RuleFor(c => c.Password).NotEmpty().When(c => string.IsNullOrWhiteSpace(c.Email));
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
    TimeProvider timeProvider,
    Squads.SquadDepartures departures)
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

        if (await identity.HasPasswordAsync(normalized.ActorId))
        {
            await EnsurePasswordAsync(normalized);
        }
        else
        {
            var me = await users.GetMeAsync(normalized.ActorId, cancellationToken) ?? throw AuthErrors.Unauthenticated();
            if (!string.Equals(me.Email, normalized.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                throw AuthErrors.WrongEmail();
            }
        }

        await DeleteAsync(normalized, cancellationToken);
    }

    private async Task EnsurePasswordAsync(DeleteAccountCommand normalized)
    {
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
    }

    private async Task DeleteAsync(DeleteAccountCommand normalized, CancellationToken cancellationToken)
    {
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

            // Karar 42: profil → takım → maç. Kişi önce takımlarından çıkar (kaptanlık geçer), sonra maçlarından.
            var squadIds = await departures.LockAsync(normalized.ActorId, ct);
            var locked = await matches.GetManyForUpdateAsync(plan.MatchIdsToLock, ct);
            var squads = await departures.DepartAsync(normalized.ActorId, squadIds, keepMembership: false, now, ct);
            var pending = await requests.GetPendingOfPlayerAsync(normalized.ActorId, plan.MatchIdsToLock, ct);
            AccountDeletion.Apply(normalized.ActorId, locked, pending, now, squads);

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
