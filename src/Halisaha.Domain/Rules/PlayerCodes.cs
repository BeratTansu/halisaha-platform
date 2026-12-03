using System.Security.Cryptography;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Oyuncu kodu (Dilim 10, Berat'ın fikri: oyunlardaki oyuncu etiketi gibi). Sistem üretir, oyuncu seçmez: "ad alınmış",
/// taklit ve ad değiştirme derdi yok. Kodunu veren davet edilmeyi kabul etmiş sayılır; kodla arama tek kişiyi bulur,
/// liste dönmez (G1 korunur).
/// </summary>
public static class PlayerCodes
{
    /// <summary>Karışan karakterler yok: 0/O, 1/I. 32 karakter.</summary>
    public const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    /// <summary>
    /// 8 karakter: 32^8 ≈ 1,1 trilyon. Arama IP başına dakikada 20 ile sınırlı; 1.000 IP'den sürekli denenirse bile
    /// 10.000 oyunculu bir sistemde günde 1'den az isabet. 6 karakterde (≈ 1 milyar) aynı saldırı günde yüzlerce kod bulurdu.
    /// </summary>
    public const int Length = 8;

    public const string DisplayPrefix = "HS-";

    /// <summary>Rastgele yeni kod, kriptografik rastgelelikle (tahmin edilemesin).</summary>
    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    public static bool IsValid(string? code) =>
        code is { Length: Length } && code.All(c => Alphabet.Contains(c, StringComparison.Ordinal));

    /// <summary>
    /// Kullanıcının yazdığını saklanan biçime çevirir: boşluk ve tire atılır, büyük harfe çevrilir, başta "HS" ya da "#"
    /// varsa atılır. "hs-7k2q 9mxa" → "7K2Q9MXA". Geçerli değilse <c>false</c>.
    /// </summary>
    public static bool TryNormalize(string? input, out string code)
    {
        code = string.Empty;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 32)
        {
            return false;
        }

        var compact = new string([.. input.Where(c => !char.IsWhiteSpace(c) && c != '-')]).ToUpperInvariant();
        if (compact.StartsWith('#'))
        {
            compact = compact[1..];
        }

        if (compact.Length == Length + 2 && compact.StartsWith("HS", StringComparison.Ordinal))
        {
            compact = compact[2..];
        }

        if (!IsValid(compact))
        {
            return false;
        }

        code = compact;
        return true;
    }

    /// <summary>Gösterim: "HS-7K2Q-9MXA" (dörtlü gruplar okunur, yazarken kolay).</summary>
    public static string Display(string code)
    {
        if (!IsValid(code))
        {
            throw new ArgumentException("Not a player code.", nameof(code));
        }

        return $"{DisplayPrefix}{code[..4]}-{code[4..]}";
    }
}
