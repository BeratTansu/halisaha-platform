using Halisaha.Application.Abstractions.Identity;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Identity;

/// <summary>
/// <see cref="IIdentityService"/>'in ASP.NET Identity adapter'ı. UserManager ve SignInManager'ı kullanır ve
/// sonuçlarını (IdentityResult, SignInResult) Application'ın sonuç tiplerine çevirir; Identity tipleri bu sınıfın
/// dışına çıkmaz. UserManager scoped'tır ve store'u DI'daki HalisahaDbContext'i alır: aynı scope'taki
/// UnitOfWork'ün transaction'ına katılır.
/// </summary>
internal sealed class IdentityService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    HalisahaDbContext context) : IIdentityService
{
    // Kodlar IdentityErrorDescriber metotlarının adlarıdır; nameof derleme anında doğrular.
    private static readonly HashSet<string> PasswordErrorCodes =
    [
        nameof(IdentityErrorDescriber.PasswordTooShort),
        nameof(IdentityErrorDescriber.PasswordRequiresDigit),
        nameof(IdentityErrorDescriber.PasswordRequiresLower),
        nameof(IdentityErrorDescriber.PasswordRequiresUpper),
        nameof(IdentityErrorDescriber.PasswordRequiresNonAlphanumeric),
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars),
    ];

    public async Task<IdentityCreationResult> CreateUserAsync(NewIdentityUser user, string password)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(password);

        var applicationUser = NewUser(user);

        // Sıra (Identity 10.0.14 kaynağında doğrulandı): parola doğrulama + hash -> kullanıcı doğrulama
        // (RequireUniqueEmail: FindByEmailAsync) -> store: Context.Add + SaveChangesAsync (commit yok).
        var result = await userManager.CreateAsync(applicationUser, password);

        return result.Succeeded ? IdentityCreationResult.Success : Map(user.UserId, result.Errors);
    }

    public const string GoogleProvider = "Google";

    public async Task<GoogleAccountMatch> FindGoogleAccountAsync(string subject, string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentNullException.ThrowIfNull(email);
        if (await userManager.FindByLoginAsync(GoogleProvider, subject) is { } linked)
        {
            return new GoogleAccountMatch(linked.Id, null, false);
        }

        var owner = await userManager.FindByEmailAsync(email);
        return new GoogleAccountMatch(null, owner?.Id, owner?.EmailConfirmed ?? false);
    }

    public async Task AddGoogleLoginAsync(Guid userId, string subject)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"User {userId} does not exist; a Google account cannot be linked.");
        var result = await userManager.AddLoginAsync(user, new UserLoginInfo(GoogleProvider, subject, GoogleProvider));
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity could not link a Google account to user {userId}: {string.Join(", ", result.Errors.Select(e => e.Code))}.");
        }
    }

    public async Task<IdentityCreationResult> CreateGoogleUserAsync(NewIdentityUser user, string subject, bool emailConfirmed)
    {
        ArgumentNullException.ThrowIfNull(user);
        var applicationUser = NewUser(user);
        applicationUser.EmailConfirmed = emailConfirmed;
        var result = await userManager.CreateAsync(applicationUser);
        if (!result.Succeeded)
        {
            return Map(user.UserId, result.Errors);
        }

        await AddGoogleLoginAsync(user.UserId, subject);
        return IdentityCreationResult.Success;
    }

    public Task<bool> HasPasswordAsync(Guid userId) => context.Users.AnyAsync(u => u.Id == userId && u.PasswordHash != null);

    private static ApplicationUser NewUser(NewIdentityUser user) =>
        new()
        {
            Id = user.UserId,
            // UserName = Id (C2): hiç değişmez, e-posta değişse bile senkron tutulacak bir şey yok. Giriş e-postayla.
            UserName = user.UserId.ToString(),
            Email = user.Email,
            FirstName = user.FirstName,
            LastName = user.LastName,
            PhoneNumber = user.PhoneNumber,
            CreatedAt = user.CreatedAt,
            AdultConfirmedAt = user.AdultConfirmedAt,
        };

    public async Task<CredentialVerificationResult> VerifyCredentialsAsync(string email, string password)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);

        // NormalizedEmail üzerinden arar: büyük/küçük harf farkı burada giderilir.
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            // Kayıtsız e-posta: DB'ye yazılmaz, hash doğrulanmaz. Gövde parola yanlışla aynı, süre değil (L3).
            return CredentialVerificationResult.InvalidCredentials;
        }

        // CheckPasswordSignInAsync 2FA'yı hiç sormaz: 2FA'lı bir kullanıcı parola doğruysa Success alırdı ve
        // ikinci adım sessizce atlanırdı. 2FA bu akışta desteklenmiyor; açılırsa login yeniden tasarlanmalı.
        if (user.TwoFactorEnabled)
        {
            throw new InvalidOperationException(
                $"User {user.Id} has two-factor authentication enabled, which the login flow does not support.");
        }

        // Identity 10.0.12 ve 10.0.14 kaynağında aynı (Karar 11): önce kilit (parolaya bakılmaz), sonra parola.
        // Doğruysa sayaç sıfırlanır; sıfırlama eşzamanlılık yüzünden başarısızsa Failed döner. Yanlışsa sayaç
        // artırılır; 5'e ulaşınca kilit konur ve LockedOut döner. Her ikisi de kendi SaveChanges'iyle yazar.
        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            // Roller parola doğrulandıktan SONRA okunur (ek bir sorgu, yalnızca başarılı girişte). Önce okunsaydı
            // yanlış parolalı isteğe de DB işi yaptırırdı; sonuca yine girmezdi ama gereksizdi.
            var roles = await userManager.GetRolesAsync(user);
            return CredentialVerificationResult.Succeeded(user.Id, [.. roles]);
        }

        if (result.IsLockedOut)
        {
            return CredentialVerificationResult.LockedOut;
        }

        // Mevcut ayarlarla oluşamaz (SignIn.RequireConfirmed* kapalı; CheckPasswordSignInAsync RequiresTwoFactor
        // döndürmez). Oluşursa bir ayar değişmiştir: 401 gibi gösterilmez, 500 olarak görünür kalır.
        if (result.IsNotAllowed || result.RequiresTwoFactor)
        {
            throw new InvalidOperationException(
                $"Unexpected sign-in result for user {user.Id}: {result}. Check the Identity SignIn options.");
        }

        return CredentialVerificationResult.InvalidCredentials;
    }

    public async Task<CredentialVerificationResult?> VerifyPasswordAsync(Guid userId, string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return null;
        }

        // Login'deki VerifyCredentialsAsync ile aynı çağrı: önce kilit, sonra parola; yanlışsa sayaç artar.
        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);

        // Sayaç kaydedildi; kullanıcı izlenmeye devam etmesin. Bu doğrulamadan sonra açılan transaction'ın ilk okuması
        // maç kilidi olabilir (hesap silme) ve kilit protokolü change tracker'ı boş ister.
        context.Entry(user).State = EntityState.Detached;
        if (result.Succeeded)
        {
            return CredentialVerificationResult.Succeeded(user.Id, roles: []);
        }

        if (result.IsLockedOut)
        {
            return CredentialVerificationResult.LockedOut;
        }

        if (result.IsNotAllowed || result.RequiresTwoFactor)
        {
            throw new InvalidOperationException(
                $"Unexpected sign-in result for user {user.Id}: {result}. Check the Identity SignIn options.");
        }

        return CredentialVerificationResult.InvalidCredentials;
    }

    public async Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword)
    {
        ArgumentNullException.ThrowIfNull(currentPassword);
        ArgumentNullException.ThrowIfNull(newPassword);

        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"User {userId} does not exist; its password cannot be changed.");

        // Identity: yeni parolayı doğrular, eskisini doğrular, hash'i ve SecurityStamp'ı yazar (kendi SaveChanges'i;
        // açık transaction'ın içinde kalır).
        var result = await userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (result.Succeeded)
        {
            return PasswordChangeResult.Success;
        }

        var codes = result.Errors.Select(e => e.Code).ToList();
        if (codes.Contains(nameof(IdentityErrorDescriber.PasswordMismatch)))
        {
            return PasswordChangeResult.WrongPassword;
        }

        var unexpected = codes.Where(code => !PasswordErrorCodes.Contains(code)).ToList();
        if (unexpected.Count > 0)
        {
            throw new InvalidOperationException(
                $"Identity returned unexpected errors while changing the password of user {userId}: {string.Join(", ", unexpected)}.");
        }

        return PasswordChangeResult.Rejected([.. result.Errors.Select(e => e.Description)]);
    }

    public async Task<PasswordResetTicket?> CreatePasswordResetAsync(string email)
    {
        ArgumentNullException.ThrowIfNull(email);

        // NormalizedEmail üzerinden arar (büyük/küçük harf). Silinmiş hesabın adresi teslim edilemez bir adrese çevrilmiş ve
        // parolası yoktur (AccountStore.AnonymizeAsync): ona sıfırlama gönderilmez.
        var user = await userManager.FindByEmailAsync(email);
        if (user is null || !await CanHavePasswordAsync(user))
        {
            return null;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        return new PasswordResetTicket(user.Id, user.Email!, user.FirstName, token);
    }

    public async Task<PasswordResetResult> ResetPasswordAsync(Guid userId, string token, string newPassword)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(newPassword);

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !await CanHavePasswordAsync(user))
        {
            return PasswordResetResult.InvalidToken; // hesap yok ya da silinmiş: bağlantı geçersiz, nedeni söylenmez
        }

        // Identity: önce token'ı doğrular (geçersizse hiçbir şey yazmaz), sonra yeni parolayı; ikisi de tamamsa hash'i ve
        // SecurityStamp'ı yazar (kendi SaveChanges'i; açık transaction'ın içinde kalır). Damga değişince bu token tükenir.
        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            var codes = result.Errors.Select(e => e.Code).ToList();
            if (codes.Contains(nameof(IdentityErrorDescriber.InvalidToken)))
            {
                return PasswordResetResult.InvalidToken;
            }

            var unexpected = codes.Where(code => !PasswordErrorCodes.Contains(code)).ToList();
            if (unexpected.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Identity returned unexpected errors while resetting the password of user {userId}: {string.Join(", ", unexpected)}.");
            }

            return PasswordResetResult.Rejected([.. result.Errors.Select(e => e.Description)]);
        }

        // Adresinin sahibi olduğunu kanıtlayan kişi kilitte beklemesin; yanlış deneme sayacı da sıfırdan başlar.
        if (await userManager.IsLockedOutAsync(user))
        {
            Ensure(await userManager.SetLockoutEndDateAsync(user, null), userId);
        }

        Ensure(await userManager.ResetAccessFailedCountAsync(user), userId);

        // Dilim 37: maildeki bağlantıyı açabildi, adres onun. Bundan sonra aynı adresli Google hesabı parola sorulmadan bağlanabilir.
        // Adresi önceden kapan biri varsa parolası az önce değişti, oturumları da kapanıyor.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            Ensure(await userManager.UpdateAsync(user), userId);
        }

        return PasswordResetResult.Success;
    }

    // Silinmiş hesabın ne parolası ne Google bağı var. Yalnızca Google'la açılmış hesap bu yolla kendine parola koyabilir (Dilim 37).
    private async Task<bool> CanHavePasswordAsync(ApplicationUser user) =>
        user.PasswordHash is not null || (await userManager.GetLoginsAsync(user)).Count > 0;

    private static void Ensure(IdentityResult result, Guid userId)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity could not unlock user {userId} after a password reset: {string.Join(", ", result.Errors.Select(e => e.Code))}.");
        }
    }

    public async Task<bool> AnyUserInRoleAsync(string role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        // Rol yoksa store boş liste döner (exception değil). Admin sayısı birkaç kişi; listeyi yüklemek sorun değil.
        return (await userManager.GetUsersInRoleAsync(role)).Count > 0;
    }

    public async Task<IReadOnlyList<string>?> GetRolesAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is null ? null : [.. await userManager.GetRolesAsync(user)];
    }

    public async Task EnsureRoleExistsAsync(string role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        if (await roleManager.RoleExistsAsync(role))
        {
            return;
        }

        // RoleManager aynı scoped HalisahaDbContext'i kullanır: ekleme UnitOfWork'ün transaction'ına katılır.
        var result = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity could not create role '{role}': {string.Join(", ", result.Errors.Select(e => e.Code))}.");
        }
    }

    public async Task AddToRoleAsync(Guid userId, string role)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);

        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException($"User {userId} does not exist; it cannot be given role '{role}'.");

        var result = await userManager.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity could not give role '{role}' to user {userId}: {string.Join(", ", result.Errors.Select(e => e.Code))}.");
        }
    }

    private static IdentityCreationResult Map(Guid userId, IEnumerable<IdentityError> identityErrors)
    {
        var errors = identityErrors.ToList();

        // Önce beklenmeyenler: GUID UserName kararı altında DuplicateUserName/InvalidUserName oluşmamalı;
        // oluşursa bizim hatamızdır ve 400 gibi gösterilmez. Mesaj yalnızca kodları ve Id'yi içerir (e-posta yok:
        // log'a kişisel veri yazılmaz), teşhis için yeterli.
        var unexpected = errors.Where(e => !IsExpected(e.Code)).Select(e => e.Code).ToList();
        if (unexpected.Count > 0)
        {
            throw new InvalidOperationException(
                $"Identity returned unexpected errors while creating user {userId}: {string.Join(", ", unexpected)}.");
        }

        if (errors.Any(e => e.Code == nameof(IdentityErrorDescriber.DuplicateEmail)))
        {
            return IdentityCreationResult.EmailTaken;
        }

        return IdentityCreationResult.Rejected(errors
            .Select(e => new IdentityFieldError(
                PasswordErrorCodes.Contains(e.Code) ? IdentityField.Password : IdentityField.Email,
                e.Description))
            .ToList());
    }

    private static bool IsExpected(string code) =>
        PasswordErrorCodes.Contains(code)
        || code == nameof(IdentityErrorDescriber.InvalidEmail)
        || code == nameof(IdentityErrorDescriber.DuplicateEmail);
}
