using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>
/// Kimlik (kayıt/giriş) hataları. Bir domain kuralı değil, ama Domain'deki hata sınıflarıyla aynı kalıbı izler:
/// tür, kod ve mesaj tek yerde. EmailTaken iki yoldan fırlatılır: Register handler'ı (Identity'nin DuplicateEmail
/// sonucu) ve PostgresErrorTranslator (EmailIndex yarışı, 23505). Login hataları yalnızca Login handler'ından.
/// </summary>
public static class AuthErrors
{
    public const string UnauthenticatedCode = "auth.unauthenticated";
    public const string ForbiddenCode = "auth.forbidden";

    /// <summary>
    /// L3 + auth sözleşmesi (Karar 11): "bu token ile seni tanıyamıyorum". Token yok, geçersiz, süresi dolmuş ya da
    /// sahibi artık sistemde yok: hepsi aynı cevabı alır, istemcinin tek kuralı oturumu kapatmaktır. API iki yerden
    /// üretir: JwtBearer challenge'ı (token kendisi geçersiz) ve aktörü bulamayan handler'lar (bu fabrika).
    /// </summary>
    public static DomainException Unauthenticated() =>
        DomainException.Unauthenticated(UnauthenticatedCode, "Authentication is required.");

    /// <summary>Kimlik tamam, yetki yok (L3). İstemci oturumu kapatmaz.</summary>
    public static DomainException Forbidden() =>
        DomainException.Forbidden(ForbiddenCode, "You do not have permission to perform this action.");

    /// <summary>
    /// Dilim 11: yenileme reddedildi. Çerez yok, token bilinmiyor, oturum bitti, çıkış yapıldı ya da tekrar kullanım
    /// yüzünden oturum iptal edildi: hepsi aynı cevap, sebebi söylenmez. İstemcinin tek kuralı tekrar giriş istemektir;
    /// bu 401'de bir daha yenileme denemez (yoksa sonsuz döngü).
    /// </summary>
    public static DomainException RefreshInvalid() =>
        DomainException.Unauthenticated("auth.refresh_invalid", "The session has ended. Please sign in again.");

    /// <summary>
    /// Dilim 17: parola değiştirme ve hesap silmede girilen mevcut parola yanlış. 400, 401 değil: kimlik (token) tamam,
    /// istemci oturumu kapatmamalı; yanlış olan gövdedeki bir alan. Login'in sayacını artırır (5'te kilit).
    /// </summary>
    public static DomainException WrongPassword() =>
        DomainException.Validation("auth.wrong_password", "The current password is not correct.");

    /// <summary>Dilim 37: parolası olmayan hesabı silerken onay için yazılan e-posta hesabınki değil.</summary>
    public static DomainException WrongEmail() =>
        DomainException.Validation("auth.wrong_email", "The email address does not match the account.");

    /// <summary>Dilim 37: Google'dan döndükten sonra 15 dakika geçti ya da bu tarayıcıda başlamadı. İstemci "yeniden dene" der.</summary>
    public static DomainException GoogleExpired() =>
        DomainException.NotFound("auth.google_expired", "The Google sign-in has expired. Please start again.");

    /// <summary>Dilim 37: yönetici hesabı yalnızca parolayla açılır; bir Google hesabı ele geçerse panel açılmasın.</summary>
    public static DomainException GoogleNotForAdmins() =>
        DomainException.Forbidden("auth.google_admin", "Admin accounts sign in with a password.");

    /// <summary>
    /// Dilim 23a: sıfırlama bağlantısı geçersiz (süresi dolmuş, kullanılmış, bozuk ya da başka bir hesabın). 400: istek
    /// bozuk; hangi nedenle olduğu söylenmez, istemci yeni bağlantı istemeyi önerir.
    /// </summary>
    public static DomainException InvalidResetToken() =>
        DomainException.Validation("auth.invalid_reset_token", "This password reset link is invalid or has expired. Request a new one.");

    public const string SuspendedCode = "account.suspended";

    /// <summary>
    /// Dilim 26 Parti 2 (V2 A): hesap askıda. Yalnızca parola doğruysa döner (yanlış parolada her zamanki 401): parolayı bilmeyen
    /// biri hesabın askıda olduğunu öğrenmez. 403: kimlik doğru, giriş yetkisi yok. Sebep söylenmez (D4); API cevaba itiraz adresini
    /// ekler.
    /// </summary>
    public static DomainException Suspended() =>
        DomainException.Forbidden(SuspendedCode, "This account is suspended.");

    public static DomainException EmailTaken() =>
        DomainException.Conflict("auth.email_taken", "An account with this email address already exists.");

    /// <summary>
    /// L3: e-posta kayıtlı değil ve parola yanlış aynı cevabı alır; hangisinin yanlış olduğu söylenmez.
    /// Gövde aynıdır, süre aynı değildir (kayıtsız e-postada hash doğrulanmaz): Karar 11, kabul edilen risk.
    /// </summary>
    public static DomainException InvalidCredentials() =>
        DomainException.Unauthenticated("auth.invalid_credentials", "Invalid email or password.");

    /// <summary>
    /// L4: hesap kilitli. Kilit parolaya bakılmadan kontrol edilir; cevap parolanın doğru olup olmadığını söylemez.
    /// Yalnızca kayıtlı hesaplarda oluşur, yani hesabın varlığını gösterir (kabul edilen risk).
    /// </summary>
    public static DomainException LockedOut() =>
        DomainException.TooManyRequests(
            "auth.locked_out", "Too many failed sign-in attempts. Please try again in a few minutes.");
}
