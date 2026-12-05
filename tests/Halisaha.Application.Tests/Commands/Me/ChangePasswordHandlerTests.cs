using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.Me;

/// <summary>Dilim 17, K5: mevcut parola transaction dışında (sayaç), değişiklik + diğer oturumların kapanması birlikte.</summary>
public class ChangePasswordHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeIdentityService _identity;
    private readonly FakeRefreshTokenStore _sessions;

    public ChangePasswordHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
    }

    private ChangePasswordHandler Handler => new(new ChangePasswordCommandValidator(), _identity, _sessions, _unitOfWork);

    private static ChangePasswordCommand Valid(string current = "eskiparola1", string next = "yeniparola2", string? cookie = "this-device") =>
        new(Mert, current, next, cookie);

    [Fact]
    public async Task Changes_ThenEndsTheOtherSessions_KeepingThisOne_InOneTransaction()
    {
        await Handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal((Mert, "eskiparola1", "yeniparola2"), _identity.ChangedPassword);
        Assert.Equal((Mert, (string?)"this-device"), Assert.Single(_sessions.EndedOthers));
        Assert.Equal(
            ["identity.verify_password (outside transaction)", "uow.begin", "identity.change_password (in transaction)",
             "sessions.end_others (in transaction)", "uow.commit"],
            _log.Calls);
    }

    [Fact]
    public async Task NoCookie_EndsEverySession() // istemci çerezi göndermediyse saklanacak oturum yok
    {
        await Handler.HandleAsync(Valid(cookie: null), CancellationToken.None);

        Assert.Equal((Mert, (string?)null), Assert.Single(_sessions.EndedOthers));
    }

    [Fact]
    public async Task WrongCurrentPassword_Is400_AndNothingChanges()
    {
        _identity.PasswordCheck = CredentialVerificationResult.InvalidCredentials;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal(("auth.wrong_password", DomainErrorKind.Validation), (exception.Code, exception.Kind));
        Assert.Equal(["identity.verify_password (outside transaction)"], _log.Calls);
    }

    [Fact]
    public async Task LockedOut_Is429_LikeLogin()
    {
        _identity.PasswordCheck = CredentialVerificationResult.LockedOut;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("auth.locked_out", exception.Code);
        Assert.Null(_identity.ChangedPassword);
    }

    [Fact]
    public async Task UserGone_Is401()
    {
        _identity.PasswordCheck = null;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("auth.unauthenticated", exception.Code);
    }

    [Fact]
    public async Task PolicyRejectsTheNewPassword_Is400_OnNewPassword_AndSessionsStayOpen()
    {
        _identity.PasswordChange = PasswordChangeResult.Rejected(["Passwords must have at least one digit ('0'-'9')."]);

        var exception = await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal(nameof(ChangePasswordCommand.NewPassword), Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_sessions.EndedOthers);
        Assert.Equal("uow.rollback", _log.Calls[^1]);
    }

    [Fact]
    public async Task MismatchInARace_IsStillWrongPassword()
    {
        _identity.PasswordChange = PasswordChangeResult.WrongPassword;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("auth.wrong_password", exception.Code);
        Assert.Empty(_sessions.EndedOthers);
    }

    [Theory]
    [InlineData("", "yeniparola2", nameof(ChangePasswordCommand.CurrentPassword))]
    [InlineData("eskiparola1", "", nameof(ChangePasswordCommand.NewPassword))]
    [InlineData("aynıparola1", "aynıparola1", nameof(ChangePasswordCommand.NewPassword))]
    public async Task Shape_Is400_BeforeThePasswordIsChecked(string current, string next, string field)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(Valid(current, next), CancellationToken.None));

        Assert.Equal(field, Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public void Command_ToString_HidesPasswordsAndToken()
    {
        var text = Valid().ToString();

        Assert.DoesNotContain("parola", text);
        Assert.DoesNotContain("this-device", text);
    }
}
