using FluentValidation;
using FluentValidation.Results;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Commands.Register;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Commands.Google;

public enum GoogleSignInOutcome
{
    SignedIn = 1,

    /// <summary>Hesap yok: kısa kayıt formu.</summary>
    NeedsRegistration = 2,

    /// <summary>Aynı e-postalı bir hesap var ama adresin o hesabın sahibine ait olduğu kanıtlanmamış: parolası sorulur.</summary>
    NeedsPassword = 3,

    EmailNotVerified = 4,
    Suspended = 5,
    NotForAdmins = 6,
}

public sealed record GoogleSignInResult(GoogleSignInOutcome Outcome, AuthResult? Session = null);

/// <summary>
/// Google'dan dönen kişi (Dilim 37). Güvenlik kuralı: <b>aynı e-posta tek başına hesabı açmaz.</b> Kayıtta e-posta doğrulanmıyor; biri
/// başkasının Gmail'iyle önceden hesap açmış olabilir. Google'la gelen gerçek sahip o hesaba kendiliğinden alınsaydı hesabı parolayı
/// bilen yabancıyla paylaşırdı. Kendiliğinden bağlanma yalnızca iki taraf da kesinse: bizde adres kanıtlanmış (sıfırlama maili ya da Google)
/// ve Google adresin sahibinden emin.
/// </summary>
public sealed class GoogleSignInHandler(
    IIdentityService identity, IUserQueries users, IUnitOfWork unitOfWork, IRefreshTokenStore sessions, ITokenService tokens)
{
    public async Task<GoogleSignInResult> HandleAsync(GoogleIdentity google, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(google);
        var found = await identity.FindGoogleAccountAsync(google.Subject, google.Email);
        if (found.LinkedUserId is { } linked)
        {
            return await SignInAsync(linked, link: null, cancellationToken);
        }

        if (!google.EmailVerified)
        {
            return new GoogleSignInResult(GoogleSignInOutcome.EmailNotVerified);
        }

        if (found.EmailOwnerId is not { } owner)
        {
            return new GoogleSignInResult(GoogleSignInOutcome.NeedsRegistration);
        }

        return found.EmailOwnerConfirmed && google.IsAuthoritative
            ? await SignInAsync(owner, link: google.Subject, cancellationToken)
            : new GoogleSignInResult(GoogleSignInOutcome.NeedsPassword);
    }

    private async Task<GoogleSignInResult> SignInAsync(Guid userId, string? link, CancellationToken cancellationToken)
    {
        var roles = await identity.GetRolesAsync(userId) ?? throw AuthErrors.Unauthenticated();
        if (roles.Contains(Roles.Admin))
        {
            return new GoogleSignInResult(GoogleSignInOutcome.NotForAdmins);
        }

        if (await users.IsSuspendedAsync(userId, cancellationToken))
        {
            return new GoogleSignInResult(GoogleSignInOutcome.Suspended);
        }

        IssuedRefreshToken refreshToken = null!;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (link is not null)
            {
                await identity.AddGoogleLoginAsync(userId, link);
            }

            refreshToken = await sessions.StartSessionAsync(userId, ct);
        }, cancellationToken);
        return new GoogleSignInResult(
            GoogleSignInOutcome.SignedIn, new AuthResult(userId, tokens.CreateAccessToken(userId, roles), refreshToken));
    }
}

/// <summary>Var olan hesabı parolasıyla kanıtlayıp Google'a bağlar.</summary>
public sealed record LinkGoogleCommand(GoogleIdentity Google, string? Password)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Password = ***");
        return true;
    }
}

/// <summary>
/// Girişle aynı kapı ve aynı sayaç: 401 <c>auth.invalid_credentials</c>, 429 <c>auth.locked_out</c>, 403 <c>account.suspended</c>,
/// <c>auth.google_admin</c>. Parola doğrulanmadan hiçbir şey bağlanmaz.
/// </summary>
public sealed class LinkGoogleHandler(
    IIdentityService identity, IUserQueries users, IUnitOfWork unitOfWork, IRefreshTokenStore sessions, ITokenService tokens)
{
    public async Task<AuthResult> HandleAsync(LinkGoogleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (string.IsNullOrEmpty(command.Password))
        {
            throw new ValidationException([new ValidationFailure(nameof(LinkGoogleCommand.Password), "Password is required.")]);
        }

        var check = await identity.VerifyCredentialsAsync(command.Google.Email, command.Password);
        switch (check.Status)
        {
            case CredentialVerificationStatus.Succeeded:
                break;
            case CredentialVerificationStatus.LockedOut:
                throw AuthErrors.LockedOut();
            default:
                throw AuthErrors.InvalidCredentials();
        }

        if (check.Roles.Contains(Roles.Admin))
        {
            throw AuthErrors.GoogleNotForAdmins();
        }

        if (await users.IsSuspendedAsync(check.UserId, cancellationToken))
        {
            throw AuthErrors.Suspended();
        }

        IssuedRefreshToken refreshToken = null!;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await identity.AddGoogleLoginAsync(check.UserId, command.Google.Subject);
            refreshToken = await sessions.StartSessionAsync(check.UserId, ct);
        }, cancellationToken);
        return new AuthResult(check.UserId, tokens.CreateAccessToken(check.UserId, check.Roles), refreshToken);
    }
}

/// <summary>Google'la kısa kayıt: ad Google'dan dolu gelir, ilçe ve 18 yaş onayı sorulur. E-posta formdan değil Google'dan alınır.</summary>
public sealed record RegisterWithGoogleCommand(GoogleIdentity Google, string? FirstName, string? LastName, int PreferredDistrictId, bool IsAdult)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"PreferredDistrictId = {PreferredDistrictId}, IsAdult = {IsAdult}");
        return true;
    }
}

public sealed class RegisterWithGoogleCommandValidator : AbstractValidator<RegisterWithGoogleCommand>
{
    public RegisterWithGoogleCommandValidator()
    {
        RuleLevelCascadeMode = CascadeMode.Stop;
        RuleFor(c => c.FirstName).NotEmpty().MaximumLength(RegisterCommandValidator.MaxNameLength);
        RuleFor(c => c.LastName).NotEmpty().MaximumLength(RegisterCommandValidator.MaxNameLength);
        RuleFor(c => c.IsAdult).Equal(true).WithMessage("You must confirm that you are 18 or older.");
    }
}

/// <summary>
/// <see cref="RegisterHandler"/>'ın Google'lı eşi: kullanıcı (parolasız), Google bağı, profil ve oturum tek transaction'da. 400 şekil ve
/// <c>profile.district_not_found</c>; 409 <c>auth.email_taken</c> (bu arada aynı adresle hesap açıldı).
/// </summary>
public sealed class RegisterWithGoogleHandler(
    IValidator<RegisterWithGoogleCommand> validator,
    ILocationQueries locations,
    IIdentityService identity,
    IPlayerProfileRepository profiles,
    IUnitOfWork unitOfWork,
    IRefreshTokenStore sessions,
    ITokenService tokens,
    TimeProvider timeProvider)
{
    public async Task<AuthResult> HandleAsync(RegisterWithGoogleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var normalized = command with { FirstName = command.FirstName?.Trim(), LastName = command.LastName?.Trim() };
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);
        if (!await locations.DistrictExistsAsync(normalized.PreferredDistrictId, cancellationToken))
        {
            throw ProfileErrors.DistrictNotFound();
        }

        var userId = Guid.NewGuid();
        var profile = PlayerProfile.WithoutPosition(userId, normalized.PreferredDistrictId);
        var now = timeProvider.GetUtcNow();
        var newUser = new NewIdentityUser(
            userId, normalized.Google.Email, normalized.FirstName!, normalized.LastName!, PhoneNumber: null, now, AdultConfirmedAt: now);

        IssuedRefreshToken refreshToken = null!;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var created = await identity.CreateGoogleUserAsync(newUser, normalized.Google.Subject, normalized.Google.IsAuthoritative);
            if (created.Status != IdentityCreationStatus.Succeeded)
            {
                throw AuthErrors.EmailTaken(); // parolasız kayıtta başka beklenen ret yok
            }

            profiles.Add(profile);
            refreshToken = await sessions.StartSessionAsync(userId, ct);
        }, cancellationToken);
        return new AuthResult(userId, tokens.CreateAccessToken(userId, roles: []), refreshToken);
    }
}
