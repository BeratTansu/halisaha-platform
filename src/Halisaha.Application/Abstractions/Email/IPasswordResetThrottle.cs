namespace Halisaha.Application.Abstractions.Email;

/// <summary>
/// Aynı adrese sıfırlama mailinin sıklık sınırı (Dilim 23a): pencere içinde ikinci istek mail göndermez. IP limiti tek
/// bir makineden gelen seli durdurur; bu sınır başka başka makinelerden aynı kişinin kutusunu doldurmayı. Adres hesabı
/// olsun olmasın sayılır: sınır hesabın varlığını ele vermez.
/// </summary>
public interface IPasswordResetThrottle
{
    /// <param name="normalizedEmail">Küçük harfe çevrilmiş, kırpılmış adres.</param>
    /// <returns>Bu istek mail gönderebilir mi.</returns>
    bool TryAcquire(string normalizedEmail);
}
