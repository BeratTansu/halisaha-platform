namespace Halisaha.Application.Abstractions.Identity;

/// <summary>
/// Kimliği doğrulanmış bir kullanıcı için access token üretir. Port Application'da, JWT implementasyonu
/// Infrastructure'da (Karar 6, Karar 11). Login parolayı doğruladıktan sonra, Register transaction commit
/// edildikten sonra çağırır; transaction içinde çağrılmaz, böylece var olmayan bir kullanıcıya token verilmez.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Token kullanıcının Id'sini (L2: <c>sub</c>) ve varsa rollerini (<c>role</c>, Dilim 6) taşır; e-posta ve ad
    /// token'a girmez. Roller zorunlu parametre: çağıran her yer bilerek karar verir (Register boş liste verir,
    /// Login doğrulanan kullanıcının rollerini verir); unutmak derleme hatasıdır.
    /// Rol token'da olduğu için yetkisi alınan bir admin, token'ının süresi bitene kadar admin kalır
    /// (kabul edilen risk, Güvenlik ve KVKK dokümanı). Senkron: imzalama bellekte yapılır, I/O yoktur.
    /// </summary>
    AccessToken CreateAccessToken(Guid userId, IReadOnlyCollection<string> roles);
}
