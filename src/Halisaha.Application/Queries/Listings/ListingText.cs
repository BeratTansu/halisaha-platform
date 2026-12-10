using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Halisaha.Application.Queries.Listings;

/// <summary>
/// İlan metni için ortak karşılaştırma biçimi: Türkçe küçük harf, aksansız (ı→i, ş→s…), tek boşluk. "Kartal Arena'da" ile
/// "KARTAL ARENA'DA" ve modelin "kartal arenada" alıntısı aynı tabana iner. Yalnızca karşılaştırmak için; gösterilen metin değişmez.
/// </summary>
internal static partial class ListingText
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Fold(string text)
    {
        var lower = text.ToLower(Turkish);
        var builder = new StringBuilder(lower.Length);
        foreach (var c in lower)
        {
            builder.Append(c switch
            {
                'ı' or 'î' => 'i',
                'ş' => 's',
                'ğ' => 'g',
                'ü' or 'û' => 'u',
                'ö' => 'o',
                'ç' => 'c',
                'â' => 'a',
                '’' or '`' or '´' => '\'',
                _ => c,
            });
        }

        return Spaces().Replace(builder.ToString(), " ").Trim();
    }

    /// <summary>Harf ve rakam dizileri, katlanmış. "Arena'da" → "arena", "da".</summary>
    public static IEnumerable<string> Words(string text) => WordPattern().Matches(Fold(text)).Select(m => m.Value);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();
}
