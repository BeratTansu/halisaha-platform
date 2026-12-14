using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.Login;

/// <summary>
/// Handler'ın akışı sahte port'larla. Gerçek kilit ve sayaç davranışı Infrastructure testlerinde (gerçek Identity,
/// gerçek PostgreSQL); HTTP eşlemesi (401/429) Api testlerinde.
/// </summary>
public class LoginHandlerTests
{
    private static readonly Guid UserId = Guid.Parse("3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeIdentityService _identity;
    private readonly FakeTokenService _tokens;
    private readonly FakeRefreshTokenStore _sessions;
    private readonly FakeUserQueries _users = new();
    private readonly LoginHandler _handler;

    public LoginHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _tokens = new FakeTokenService(_log);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
        _users.Log = _log;
        _handler = new LoginHandler(new LoginCommandValidator(), _identity, _users, _unitOfWork, _sessions, _tokens);
    }

    [Fact]
    public async Task Suspended_IsForbidden_AfterThePasswordCheck_AndStartsNoSession()
    {
        // Parti 2 (V2 A): Mert'in parolası doğru ama hesabı askıda.
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(UserId, roles: []);
        _users.Suspended.Add(UserId);

        var exception = await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new LoginCommand("mert@example.com", "halisaha1"), CancellationToken.None));

        Assert.Equal((DomainErrorKind.Forbidden, "account.suspended"), (exception.Kind, exception.Code));
        Assert.Equal(["identity.verify (outside transaction)", "users.is_suspended"], _log.Calls);
    }

    [Fact]
    public async Task WrongPassword_OnASuspendedAccount_IsTheUsual401_AndNeverAsksAboutTheSuspension()
    {
        _identity.VerificationResult = CredentialVerificationResult.InvalidCredentials;
        _users.Suspended.Add(UserId);

        var exception = await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new LoginCommand("mert@example.com", "yanlis"), CancellationToken.None));

        Assert.Equal("auth.invalid_credentials", exception.Code);
        Assert.DoesNotContain("users.is_suspended", _log.Calls);
    }

    [Fact]
    public async Task ValidCredentials_VerifyOutsideAnyTransaction_ThenStartASession_ThenCreateToken()
    {
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(UserId, roles: []);

        await _handler.HandleAsync(new LoginCommand("ahmet@example.com", "halisaha1"), CancellationToken.None);

        // Sıra: doğrulama transaction dışında (sayaç hemen kalıcı), oturum kendi transaction'ında, access token
        // commit'ten sonra.
        Assert.Equal(
        [
            "identity.verify (outside transaction)",
            "users.is_suspended",
            "uow.begin",
            "sessions.start (in transaction)",
            "uow.commit",
            "tokens.create",
        ], _log.Calls);
    }

    [Fact]
    public async Task InvalidCredentialsOrLockedOut_StartNoSession()
    {
        _identity.VerificationResult = CredentialVerificationResult.InvalidCredentials;
        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new LoginCommand("ahmet@example.com", "yanlis"), CancellationToken.None));
        _identity.VerificationResult = CredentialVerificationResult.LockedOut;
        await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(new LoginCommand("ahmet@example.com", "yanlis"), CancellationToken.None));

        Assert.Null(_sessions.StartedFor);
        Assert.DoesNotContain("uow.begin", _log.Calls);
    }

    [Fact]
    public async Task ValidCredentials_ReturnTheSessionOfTheVerifiedUser()
    {
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(UserId, roles: []);

        var result = await _handler.HandleAsync(new LoginCommand("ahmet@example.com", "halisaha1"), CancellationToken.None);

        Assert.Equal(UserId, _sessions.StartedFor);
        Assert.Equal($"refresh-for-{UserId}", result.RefreshToken.Value);
        Assert.Equal(FakeRefreshTokenStore.SessionEnd, result.RefreshToken.ExpiresAt);
    }

    [Fact]
    public async Task ValidCredentials_ReturnTheVerifiedUserAndATokenForThatUser()
    {
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(UserId, roles: []);

        var result = await _handler.HandleAsync(new LoginCommand("ahmet@example.com", "halisaha1"), CancellationToken.None);

        Assert.Equal(UserId, result.UserId);
        Assert.Equal(UserId, _tokens.ReceivedUserId);
        Assert.Equal($"token-for-{UserId}", result.AccessToken.Value);
        Assert.Equal(FakeTokenService.Lifetime, result.AccessToken.ExpiresIn);
    }

    [Fact]
    public async Task Admin_TheVerifiedRolesGoIntoTheToken()
    {
        _identity.VerificationResult = CredentialVerificationResult.Succeeded(UserId, roles: [Roles.Admin]);

        await _handler.HandleAsync(new LoginCommand("admin@example.com", "halisaha1"), CancellationToken.None);

        // Rolü handler uydurmaz, kimlik sisteminin doğruladığı kullanıcıdan alır.
        Assert.Equal([Roles.Admin], _tokens.ReceivedRoles);
    }

    [Fact]
    public async Task Player_TokenHasNoRoles()
    {
        await _handler.HandleAsync(new LoginCommand("ahmet@example.com", "halisaha1"), CancellationToken.None);

        Assert.Empty(_tokens.ReceivedRoles!);
    }

    [Fact]
    public async Task Email_IsTrimmedBeforeVerification_PasswordIsPassedAsIs()
    {
        await _handler.HandleAsync(new LoginCommand(" ahmet@example.com ", " halisaha1"), CancellationToken.None);

        Assert.Equal("ahmet@example.com", _identity.ReceivedEmail);
        Assert.Equal(" halisaha1", _identity.ReceivedPassword);
    }

    [Fact]
    public async Task InvalidCredentials_Throw401InvalidCredentials_AndNoTokenIsCreated()
    {
        _identity.VerificationResult = CredentialVerificationResult.InvalidCredentials;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new LoginCommand("ahmet@example.com", "yanlis-parola1"), CancellationToken.None));

        Assert.Equal(DomainErrorKind.Unauthenticated, exception.Kind);
        Assert.Equal("auth.invalid_credentials", exception.Code);
        Assert.Null(_tokens.ReceivedUserId);
    }

    [Fact]
    public async Task LockedOut_Throws429LockedOut_AndNoTokenIsCreated()
    {
        _identity.VerificationResult = CredentialVerificationResult.LockedOut;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new LoginCommand("ahmet@example.com", "halisaha1"), CancellationToken.None));

        Assert.Equal(DomainErrorKind.TooManyRequests, exception.Kind);
        Assert.Equal("auth.locked_out", exception.Code);
        Assert.Null(_tokens.ReceivedUserId);
    }

    [Fact]
    public async Task EmptyFields_ThrowValidationException_AndTouchNoPort()
    {
        // Boş parola kimlik sistemine hiç gitmez: başarısız deneme sayılmaz, hesap kilitlenmez.
        await Assert.ThrowsAsync<ValidationException>(() =>
            _handler.HandleAsync(new LoginCommand("   ", ""), CancellationToken.None));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task CancelledBeforeVerification_TouchesNoPort()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _handler.HandleAsync(new LoginCommand("ahmet@example.com", "halisaha1"), cancellation.Token));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public void SuccessfulResult_RequiresAUserId()
    {
        // Sahte değil, port'un kendi sözleşmesi: başarı Id'siz olamaz; Guid.Empty için token üretilmez.
        Assert.Throws<ArgumentException>(() => CredentialVerificationResult.Succeeded(Guid.Empty, roles: []));
    }
}
