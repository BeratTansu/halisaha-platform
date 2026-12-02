using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.CreateAdmin;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.CreateAdmin;

/// <summary>
/// İlk admin komutunun akışı sahte port'larla. Gerçek rol/kullanıcı yazımı ve rollback Infrastructure ve Api
/// testlerinde gerçek PostgreSQL ile; burada sıra, transaction sınırı ve "admin varsa dokunma" kuralı.
/// </summary>
public class CreateAdminHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeIdentityService _identity;
    private readonly CreateAdminHandler _handler;

    public CreateAdminHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _identity = new FakeIdentityService(_log, _unitOfWork);
        _handler = new CreateAdminHandler(new CreateAdminCommandValidator(), _identity, _unitOfWork, new FixedTimeProvider(Now));
    }

    [Fact]
    public async Task NoAdmin_CheckOutside_ThenRoleUserAndAssignmentInOneTransaction()
    {
        var result = await _handler.HandleAsync(new CreateAdminCommand("admin@example.com", "halisaha1"), CancellationToken.None);

        Assert.Equal(CreateAdminOutcome.Created, result.Outcome);
        Assert.Equal(
        [
            "identity.any_in_role (outside transaction)",
            "uow.begin",
            "identity.ensure_role (in transaction)",
            "identity.create (in transaction)",
            "identity.add_to_role (in transaction)",
            "uow.commit",
        ], _log.Calls);
    }

    [Fact]
    public async Task NoAdmin_TheNewUserGetsTheAdminRole_AndHasNoPhoneOrProfile()
    {
        var result = await _handler.HandleAsync(new CreateAdminCommand(" admin@example.com ", "halisaha1"), CancellationToken.None);

        var user = _identity.ReceivedUser!;
        Assert.Equal(result.UserId, user.UserId);
        Assert.Equal("admin@example.com", user.Email); // kırpıldı
        Assert.Equal("halisaha1", _identity.ReceivedPassword);
        Assert.Null(user.PhoneNumber);
        Assert.Equal(Now, user.CreatedAt);
        Assert.Equal([Roles.Admin], _identity.EnsuredRoles);
        Assert.Equal([(user.UserId, Roles.Admin)], _identity.AddedRoles);
        // Handler'ın PlayerProfile port'u yok: admin'e profil açılması yapısal olarak imkânsız (Karar 2).
    }

    [Fact]
    public async Task AdminExists_NothingIsWritten()
    {
        _identity.UserInRoleExists = true;

        var result = await _handler.HandleAsync(new CreateAdminCommand("admin@example.com", "halisaha1"), CancellationToken.None);

        Assert.Equal(CreateAdminOutcome.AlreadyExists, result.Outcome);
        Assert.Null(result.UserId);
        Assert.Equal(["identity.any_in_role (outside transaction)"], _log.Calls);
    }

    [Fact]
    public async Task EmailTaken_Throws409_AndTheRoleIsNotAssigned()
    {
        _identity.Result = IdentityCreationResult.EmailTaken;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new CreateAdminCommand("player@example.com", "halisaha1"), CancellationToken.None));

        // Var olan oyuncu admin yapılmaz; transaction geri alınır (rol oluşturma dahil).
        Assert.Equal("auth.email_taken", exception.Code);
        Assert.Empty(_identity.AddedRoles);
        Assert.Equal("uow.rollback", _log.Calls[^1]);
    }

    [Fact]
    public async Task PasswordRejectedByIdentity_ThrowsValidationException_OnThePasswordField()
    {
        _identity.Result = IdentityCreationResult.Rejected(
            [new IdentityFieldError(IdentityField.Password, "Passwords must have at least one digit.")]);

        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            _handler.HandleAsync(new CreateAdminCommand("admin@example.com", "parolasiz"), CancellationToken.None));

        Assert.Equal(nameof(CreateAdminCommand.Password), Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_identity.AddedRoles);
    }

    [Theory]
    [InlineData("", "halisaha1")]
    [InlineData("not-an-email", "halisaha1")]
    [InlineData("admin@example.com", "")]
    public async Task InvalidSettings_ThrowValidationException_AndTouchNoPort(string email, string password)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            _handler.HandleAsync(new CreateAdminCommand(email, password), CancellationToken.None));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public void Command_ToString_DoesNotRevealThePassword()
    {
        Assert.DoesNotContain("halisaha1", new CreateAdminCommand("admin@example.com", "halisaha1").ToString());
    }
}
