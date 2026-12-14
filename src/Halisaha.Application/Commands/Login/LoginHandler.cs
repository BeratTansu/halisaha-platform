using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Commands.Login;

/// <summary>
/// Login use case'i: giriş bilgilerini doğrular, başarılıysa oturum başlatır (Dilim 11) ve access token üretir.
/// Doğrulama transaction DIŞINDA: başarısız deneme sayacı kimlik sisteminin içindedir ve hemen kalıcı olmalıdır
/// (bkz. IIdentityService). Transaction yalnızca doğrulama başarılı olduktan sonra, oturumu yazmak için açılır.
/// </summary>
public sealed class LoginHandler(
    IValidator<LoginCommand> validator,
    IIdentityService identity,
    IUserQueries users,
    IUnitOfWork unitOfWork,
    IRefreshTokenStore sessions,
    ITokenService tokens)
{
    public async Task<AuthResult> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. Önce normalize, sonra doğrula (Register ile aynı sıra).
        var normalized = command.Normalize();

        // 2. İsteğin şekli (400).
        await validator.ValidateAndThrowAsync(normalized, cancellationToken);

        // 3. Kimlik doğrulama. İptal burada kontrol edilir: doğrulama başladıktan sonra iptal edilemez (port
        //    token almıyor); yarıda kalan bir istek sayacı yine de doğru günceller.
        cancellationToken.ThrowIfCancellationRequested();
        var result = await identity.VerifyCredentialsAsync(normalized.Email, normalized.Password);

        switch (result.Status)
        {
            case CredentialVerificationStatus.Succeeded:
                break;
            case CredentialVerificationStatus.InvalidCredentials:
                throw AuthErrors.InvalidCredentials(); // 401
            case CredentialVerificationStatus.LockedOut:
                throw AuthErrors.LockedOut();          // 429
            default:
                throw new InvalidOperationException($"Unknown credential verification status '{result.Status}'.");
        }

        // 3b. Dilim 26 Parti 2: askıdaki hesap (V2 A). Parola doğrulandıktan SONRA: yanlış parolaya hep aynı 401, askıyı yalnızca
        //     parolayı bilen öğrenir. Identity kilidi kullanılmaz: parola sıfırlama kilidi temizliyor, askıyı temizlememeli.
        if (await users.IsSuspendedAsync(result.UserId, cancellationToken))
        {
            throw AuthErrors.Suspended(); // 403
        }

        // 4. Oturum yalnızca doğrulanmış kullanıcıya, doğrulamadan SONRA başlar ve önce kalıcı olur.
        IssuedRefreshToken refreshToken = null!;
        await unitOfWork.ExecuteInTransactionAsync(
            async ct => refreshToken = await sessions.StartSessionAsync(result.UserId, ct), cancellationToken);

        // 5. Access token commit'ten SONRA (Register ile aynı kural): kayıt kalıcı olmadan dışarı token verilmez.
        return new AuthResult(result.UserId, tokens.CreateAccessToken(result.UserId, result.Roles), refreshToken);
    }
}
