using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Commands.PasswordReset;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.PasswordReset;

/// <summary>Dilim 23a, Karar 29: yeni parola ve bütün oturumların kapanması tek transaction'da; geçersiz bağlantıda hiçbir şey değişmez.</summary>
public class ResetPasswordHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeIdentityService _identity;
    private readonly FakeRefreshTokenStore _sessions;

    public ResetPasswordHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _sessions = new FakeRefreshTokenStore(_log, _unitOfWork);
    }

    private ResetPasswordHandler Handler => new(new ResetPasswordCommandValidator(), _identity, _sessions, _unitOfWork);

    [Fact]
    public async Task Resets_ThenEndsEverySession_InOneTransaction()
    {
        await Handler.HandleAsync(new ResetPasswordCommand(Mert, " signed-token ", "yeniparola2"), CancellationToken.None);

        Assert.Equal((Mert, "signed-token", "yeniparola2"), _identity.ResetPassword); // kopyalarken gelen boşluk kırpılır
        Assert.Equal(Mert, _sessions.EndedAllFor);
        Assert.Equal(["uow.begin", "identity.reset_password (in transaction)", "sessions.end_all (in transaction)", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task AnInvalidLink_Is400_AndNoSessionEnds()
    {
        _identity.PasswordReset = PasswordResetResult.InvalidToken;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler.HandleAsync(new ResetPasswordCommand(Mert, "old-token", "yeniparola2"), CancellationToken.None));

        Assert.Equal(("auth.invalid_reset_token", DomainErrorKind.Validation), (exception.Code, exception.Kind));
        Assert.Null(_sessions.EndedAllFor);
        Assert.Equal(["uow.begin", "identity.reset_password (in transaction)", "uow.rollback"], _log.Calls);
    }

    [Fact]
    public async Task AWeakPassword_IsAFieldError_AndNoSessionEnds()
    {
        _identity.PasswordReset = PasswordResetResult.Rejected(["Passwords must have at least one digit ('0'-'9')."]);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(new ResetPasswordCommand(Mert, "signed-token", "yeniparola"), CancellationToken.None));

        Assert.Equal(nameof(ResetPasswordCommand.NewPassword), Assert.Single(exception.Errors).PropertyName);
        Assert.Null(_sessions.EndedAllFor);
    }

    [Theory]
    [InlineData(false, "signed-token", "yeniparola2")]
    [InlineData(true, "   ", "yeniparola2")]
    [InlineData(true, "signed-token", "")]
    public async Task MissingPieces_Are400_BeforeAnythingElse(bool hasUser, string token, string password)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(new ResetPasswordCommand(hasUser ? Mert : Guid.Empty, token, password), CancellationToken.None));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public void SecretsNeverAppearInLogs() =>
        Assert.Equal($"ResetPasswordCommand {{ UserId = {Mert}, Token = ***, NewPassword = *** }}",
            new ResetPasswordCommand(Mert, "signed-token", "yeniparola2").ToString());
}
