using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeIdentityService(CallLog log, FakeUnitOfWork unitOfWork) : IIdentityService
{
    public IdentityCreationResult Result { get; set; } = IdentityCreationResult.Success;

    public NewIdentityUser? ReceivedUser { get; private set; }

    public string? ReceivedPassword { get; private set; }

    public CredentialVerificationResult VerificationResult { get; set; } =
        CredentialVerificationResult.Succeeded(Guid.Parse("8d2f4a6c-1e3b-4c5d-9a7f-0b2c4d6e8f10"), roles: []);

    public string? ReceivedEmail { get; private set; }

    /// <summary>İlk admin komutu için: rolde kullanıcı var mı sorusunun cevabı.</summary>
    public bool UserInRoleExists { get; set; }

    public List<(Guid UserId, string Role)> AddedRoles { get; } = [];

    public List<string> EnsuredRoles { get; } = [];

    public Task<IdentityCreationResult> CreateUserAsync(NewIdentityUser user, string password)
    {
        log.Record(unitOfWork.InTransaction ? "identity.create (in transaction)" : "identity.create (OUTSIDE transaction)");
        ReceivedUser = user;
        ReceivedPassword = password;
        return Task.FromResult(Result);
    }

    public Task<CredentialVerificationResult> VerifyCredentialsAsync(string email, string password)
    {
        // Login'de beklenen "OUTSIDE": sayaç güncellemesi bir transaction'ın rollback'iyle silinmemeli.
        log.Record(unitOfWork.InTransaction ? "identity.verify (in transaction)" : "identity.verify (outside transaction)");
        ReceivedEmail = email;
        ReceivedPassword = password;
        return Task.FromResult(VerificationResult);
    }

    /// <summary>Dilim 17: giriş yapmış kullanıcının parola doğrulaması; null = kullanıcı yok.</summary>
    public CredentialVerificationResult? PasswordCheck { get; set; } =
        CredentialVerificationResult.Succeeded(Guid.Parse("8d2f4a6c-1e3b-4c5d-9a7f-0b2c4d6e8f10"), roles: []);

    public PasswordChangeResult PasswordChange { get; set; } = PasswordChangeResult.Success;

    public (Guid UserId, string Current, string New)? ChangedPassword { get; private set; }

    public Task<CredentialVerificationResult?> VerifyPasswordAsync(Guid userId, string password)
    {
        log.Record(unitOfWork.InTransaction ? "identity.verify_password (in transaction)" : "identity.verify_password (outside transaction)");
        ReceivedPassword = password;
        return Task.FromResult(PasswordCheck);
    }

    public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword)
    {
        log.Record(unitOfWork.InTransaction ? "identity.change_password (in transaction)" : "identity.change_password (OUTSIDE transaction)");
        ChangedPassword = (userId, currentPassword, newPassword);
        return Task.FromResult(PasswordChange);
    }

    /// <summary>Dilim 23a: sıfırlama isteğinin sonucu; null = bu adresle hesap yok.</summary>
    public PasswordResetTicket? ResetTicket { get; set; }

    public Task<PasswordResetTicket?> CreatePasswordResetAsync(string email)
    {
        log.Record(unitOfWork.InTransaction ? "identity.create_reset (in transaction)" : "identity.create_reset (outside transaction)");
        ReceivedEmail = email;
        return Task.FromResult(ResetTicket);
    }

    public PasswordResetResult PasswordReset { get; set; } = PasswordResetResult.Success;

    public (Guid UserId, string Token, string New)? ResetPassword { get; private set; }

    public Task<PasswordResetResult> ResetPasswordAsync(Guid userId, string token, string newPassword)
    {
        log.Record(unitOfWork.InTransaction ? "identity.reset_password (in transaction)" : "identity.reset_password (OUTSIDE transaction)");
        ResetPassword = (userId, token, newPassword);
        return Task.FromResult(PasswordReset);
    }

    public Task<bool> AnyUserInRoleAsync(string role)
    {
        log.Record(unitOfWork.InTransaction ? "identity.any_in_role (in transaction)" : "identity.any_in_role (outside transaction)");
        return Task.FromResult(UserInRoleExists);
    }

    /// <summary>Yenilemede okunan roller; null = kullanıcı yok.</summary>
    public IReadOnlyList<string>? CurrentRoles { get; set; } = [];

    public Guid? RolesReadFor { get; private set; }

    public Task<IReadOnlyList<string>?> GetRolesAsync(Guid userId)
    {
        log.Record(unitOfWork.InTransaction ? "identity.get_roles (in transaction)" : "identity.get_roles (outside transaction)");
        RolesReadFor = userId;
        return Task.FromResult(CurrentRoles);
    }

    /// <summary>Dilim 37: bu Google kimliğinin bizdeki karşılığı; varsayılan: hiç yok.</summary>
    public GoogleAccountMatch GoogleMatch { get; set; } = new(null, null, EmailOwnerConfirmed: false);

    public List<(Guid UserId, string Subject)> GoogleLogins { get; } = [];

    public (NewIdentityUser User, string Subject, bool EmailConfirmed)? GoogleUser { get; private set; }

    public bool HasPassword { get; set; } = true;

    public Task<GoogleAccountMatch> FindGoogleAccountAsync(string subject, string email) => Task.FromResult(GoogleMatch);

    public Task AddGoogleLoginAsync(Guid userId, string subject)
    {
        log.Record(unitOfWork.InTransaction ? "identity.add_google (in transaction)" : "identity.add_google (OUTSIDE transaction)");
        GoogleLogins.Add((userId, subject));
        return Task.CompletedTask;
    }

    public Task<IdentityCreationResult> CreateGoogleUserAsync(NewIdentityUser user, string subject, bool emailConfirmed)
    {
        log.Record(unitOfWork.InTransaction ? "identity.create_google (in transaction)" : "identity.create_google (OUTSIDE transaction)");
        GoogleUser = (user, subject, emailConfirmed);
        return Task.FromResult(Result);
    }

    public Task<bool> HasPasswordAsync(Guid userId) => Task.FromResult(HasPassword);

    public Task EnsureRoleExistsAsync(string role)
    {
        log.Record(unitOfWork.InTransaction ? "identity.ensure_role (in transaction)" : "identity.ensure_role (OUTSIDE transaction)");
        EnsuredRoles.Add(role);
        return Task.CompletedTask;
    }

    public Task AddToRoleAsync(Guid userId, string role)
    {
        log.Record(unitOfWork.InTransaction ? "identity.add_to_role (in transaction)" : "identity.add_to_role (OUTSIDE transaction)");
        AddedRoles.Add((userId, role));
        return Task.CompletedTask;
    }
}
