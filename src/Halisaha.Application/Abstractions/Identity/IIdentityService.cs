namespace Halisaha.Application.Abstractions.Identity;

/// <summary>
/// Kimlik sisteminin Application'a açılan dar kapısı. Application ASP.NET Identity tiplerini (UserManager,
/// ApplicationUser, IdentityResult) hiç görmez; yalnızca bu arayüzü ve kendi sonuç tipini bilir.
/// </summary>
public interface IIdentityService
{
    /// <summary>
    /// Verilen Id ile kimlik oluşturur. Beklenen sonuçlar (<see cref="IdentityCreationResult"/>) değer olarak döner;
    /// beklenmeyen her şey (DB hatası, yarışta 23505, bizim hatamızı gösteren Identity sonuçları) exception olarak
    /// yukarı çıkar. Bir <c>IUnitOfWork</c> transaction'ı içinde çağrılmalıdır: Identity kullanıcıyı hemen
    /// kaydeder (kendi SaveChanges'i), ama commit transaction'ın sahibine kalır.
    /// CancellationToken almaz: UserManager.CreateAsync token kabul etmiyor; iptal UoW'ün SaveChanges/commit
    /// adımlarında geçerli olur.
    /// </summary>
    Task<IdentityCreationResult> CreateUserAsync(NewIdentityUser user, string password);

    /// <summary>
    /// E-posta ve parolayı doğrular; kilit kontrolü ve başarısız deneme sayacı (L4) bu çağrının içindedir.
    /// Bir <c>IUnitOfWork</c> transaction'ı içinde ÇAĞRILMAZ: sayaç güncellemesi kendi SaveChanges'iyle hemen
    /// kalıcı olur; dışarıdaki bir rollback başarısız denemeyi silip kilidi atlatırdı (Karar 10).
    /// E-posta normalize edilmiş (trim) gelmelidir; büyük/küçük harf farkını kimlik sistemi kendisi giderir.
    /// CancellationToken almaz: SignInManager token kabul etmiyor.
    /// </summary>
    Task<CredentialVerificationResult> VerifyCredentialsAsync(string email, string password);

    /// <summary>
    /// Giriş yapmış kullanıcının parolasını doğrular (Dilim 17: parola değiştirme, hesap silme). Login'le aynı kilit ve
    /// sayaç (L4): yanlış parola sayacı artırır, 5'te kilit; kilitliyse parolaya bakılmaz. Kullanıcı yoksa <c>null</c>.
    /// Login gibi bir <c>IUnitOfWork</c> transaction'ı içinde ÇAĞRILMAZ: rollback başarısız denemeyi silerdi.
    /// </summary>
    Task<CredentialVerificationResult?> VerifyPasswordAsync(Guid userId, string password);

    /// <summary>
    /// Parolayı değiştirir (Dilim 17); güvenlik damgası (SecurityStamp) yenilenir. Bir <c>IUnitOfWork</c> transaction'ı
    /// içinde çağrılmalıdır: oturumların iptaliyle birlikte commit ya da rollback olur. Kullanıcı yoksa exception
    /// (çağıran az önce doğruladı).
    /// </summary>
    Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword);

    /// <summary>
    /// Dilim 23a: bu e-postanın hesabı için tek kullanımlık parola sıfırlama token'ı üretir (30 dk). Hesap yoksa <c>null</c>.
    /// Hiçbir şey yazmaz (token imzalı; güvenlik damgası değişince geçersiz olur). Büyük/küçük harf farkını kimlik sistemi giderir.
    /// </summary>
    Task<PasswordResetTicket?> CreatePasswordResetAsync(string email);

    /// <summary>
    /// Dilim 23a: maildeki token'la yeni parola koyar; güvenlik damgası yenilenir (token ve diğer bağlantılar tükenir) ve hesap
    /// kilitliyse kilit açılır (kişi adresinin sahibi olduğunu kanıtladı). Bir <c>IUnitOfWork</c> transaction'ı içinde
    /// çağrılmalıdır: oturumların kapanmasıyla birlikte commit ya da rollback olur.
    /// </summary>
    Task<PasswordResetResult> ResetPasswordAsync(Guid userId, string token, string newPassword);

    /// <summary>
    /// Dilim 37: bu Google hesabına bağlı kullanıcı, yoksa aynı e-postalı kullanıcı ve adresinin kanıtlanıp kanıtlanmadığı. Yalnızca okur.
    /// </summary>
    Task<GoogleAccountMatch> FindGoogleAccountAsync(string subject, string email);

    /// <summary>Dilim 37: Google hesabını kullanıcıya bağlar. Bir <c>IUnitOfWork</c> transaction'ı içinde çağrılmalıdır.</summary>
    Task AddGoogleLoginAsync(Guid userId, string subject);

    /// <summary>
    /// Dilim 37: parolasız kullanıcı ve Google bağı. <paramref name="emailConfirmed"/>: Google adresin sahibinden emin. Bir
    /// <c>IUnitOfWork</c> transaction'ı içinde çağrılmalıdır.
    /// </summary>
    Task<IdentityCreationResult> CreateGoogleUserAsync(NewIdentityUser user, string subject, bool emailConfirmed);

    /// <summary>Dilim 37: hesabın parolası var mı (yalnızca Google'la açılmışsa yok). Kullanıcı yoksa <c>false</c>.</summary>
    Task<bool> HasPasswordAsync(Guid userId);

    /// <summary>
    /// Bu rolde en az bir kullanıcı var mı (Dilim 6, ilk admin komutu). Rol hiç oluşturulmamışsa <c>false</c>.
    /// Yalnızca okur; transaction gerektirmez.
    /// </summary>
    Task<bool> AnyUserInRoleAsync(string role);

    /// <summary>
    /// Kullanıcının şu anki rolleri (Dilim 11, yenileme). Kullanıcı yoksa <c>null</c>. Roller token'da taşınır ama
    /// her yenilemede buradan, veritabanından yeniden okunur: rolü alınan admin en geç bir access token süresi sonra
    /// admin olmaktan çıkar. Yalnızca okur; transaction gerektirmez.
    /// </summary>
    Task<IReadOnlyList<string>?> GetRolesAsync(Guid userId);

    /// <summary>
    /// Rol yoksa oluşturur, varsa hiçbir şey yapmaz. Bir <c>IUnitOfWork</c> transaction'ı içinde çağrılmalıdır:
    /// sonraki adım başarısız olursa rol de geri alınır. Beklenmeyen her sonuç exception'dır.
    /// </summary>
    Task EnsureRoleExistsAsync(string role);

    /// <summary>
    /// Var olan kullanıcıya rol verir. Bir <c>IUnitOfWork</c> transaction'ı içinde çağrılmalıdır. Kullanıcı ya da rol
    /// yoksa veya Identity reddederse exception: çağıran bu durumu kendisi hazırlamış olmalı (bizim hatamız, 500).
    /// </summary>
    Task AddToRoleAsync(Guid userId, string role);
}
