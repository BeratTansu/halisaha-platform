using System.Globalization;
using System.Text;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>Organizatörün +1 için yazdıkları (Dilim 17). <paramref name="Id"/> var olan +1'i gösterir; yeni +1'de <c>null</c>.</summary>
public sealed record GuestEntry(Guid? Id, string? Name, Position? Position)
{
    public static GuestEntry Anonymous { get; } = new(null, null, null);
}

/// <summary>
/// +1'in adı (Dilim 17, G2): "Eren Erkul" → "Eren E.". Soyadın tamamı hiçbir yerde saklanmaz; kural tek yerde, sunucuda.
/// Boş = ad yok. Kabul edilen: harf, boşluk, tire, kesme işareti ve nokta (kısaltma); kısaltmadan önce 2–30 karakter. Kısa ad
/// yeniden gelirse aynı kalır ("Eren E." → "Eren E."): istemci düzenlerken saklı adı geri gönderir.
/// </summary>
public static class GuestNames
{
    public const int MinLength = 2;
    public const int MaxLength = 30;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string? Shorten(string? raw)
    {
        var words = (raw ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return null;
        }

        var joined = string.Join(' ', words);
        // Her kelimede en az bir harf: ".." ya da "Eren ." ad değil.
        if (joined.Length is < MinLength or > MaxLength
            || !joined.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '’' or '.')
            || !words.All(word => word.Any(char.IsLetter)))
        {
            throw DomainException.Validation(
                "guest.invalid_name", $"A guest name is {MinLength}–{MaxLength} letters (spaces, hyphens, apostrophes and dots allowed).");
        }

        if (words.Length == 1)
        {
            return words[0];
        }

        var initial = words[^1].First(char.IsLetter);
        return new StringBuilder(string.Join(' ', words[..^1]))
            .Append(' ').Append(char.ToUpper(initial, Turkish)).Append('.')
            .ToString();
    }
}
