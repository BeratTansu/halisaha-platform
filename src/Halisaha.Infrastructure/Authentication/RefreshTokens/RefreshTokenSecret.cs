using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <summary>
/// Refresh token'ın düz değeri ve özeti (Dilim 11). Değer 32 rastgele bayttır (256 bit), URL ve çerez için güvenli
/// Base64Url biçiminde 43 karakter. Veritabanına yalnızca SHA-256 özeti yazılır: tablo sızsa bile içindeki hiçbir
/// satır oturum açmaya yetmez. Parola gibi yavaş bir hash (PBKDF2, bcrypt) gerekmez: yavaş hash tahmin edilebilir,
/// düşük entropili girdiyi korur; 2^256 olasılıklı rastgele değeri tahmin etmek zaten mümkün değildir.
/// </summary>
internal static class RefreshTokenSecret
{
    public const int ByteLength = 32;

    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteLength));

    /// <summary>
    /// İstemciden gelen her metnin özeti; biçimi kontrol edilmez. Bozuk bir değer de özetlenir ve bulunamaz:
    /// "biçim yanlış" ile "böyle bir token yok" aynı cevabı alır.
    /// </summary>
    public static byte[] Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }
}
