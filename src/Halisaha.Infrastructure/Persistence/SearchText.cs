namespace Halisaha.Infrastructure.Persistence;

/// <summary>
/// Türkçe'de harf duyarsız arama: "ISTANBUL", "İstanbul" ve "ıstanbul" aynı metne iner. Harf eşlemesi elle yazılı: PostgreSQL'in
/// <c>lower()</c>'ı İ/ı'yı veritabanının diline göre çevirir, canlı ile test farklı sonuç verirdi.
/// </summary>
internal static class SearchText
{
    public const string From = "ÇçĞğİIıÖöŞşÜüÂâ";
    public const string To = "ccggiiioossuuaa";

    /// <summary>PostgreSQL'in <c>translate()</c>'i; yalnızca sorgunun içinde (HalisahaDbContext eşler).</summary>
    public static string Translate(string text, string from, string to) =>
        throw new InvalidOperationException("Only usable inside a database query.");

    /// <summary>Aranan kelime için aynı eşleme, bellekte.</summary>
    public static string Fold(string word) =>
        string.Concat(word.Select(c => From.IndexOf(c, StringComparison.Ordinal) is >= 0 and var i ? To[i] : c)).ToLowerInvariant();
}
