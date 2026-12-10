using System.Text.RegularExpressions;

namespace Halisaha.Application.Queries.Listings;

/// <summary>
/// Modele gitmeden önce ilan metninden kişisel veriyi çıkarır (karar 19-8, K-A: "kişisel veri göndermeyen tasarım").
/// E-posta → <c>[E-POSTA]</c>, telefon (10+ rakam) → <c>[TELEFON]</c>, yaygın Türkçe ad ve soyadlar → <c>[AD]</c>. Bizdeki saha
/// adlarında geçen kelimeler maskelenmez ("Yıldız Halı Saha" bozulmasın). En iyi çaba: lakap ya da listede olmayan ad kaçabilir;
/// kalan risk kabul edildi ve kartta "isim yazma" uyarısı var. Maç bilgisi için ad gerekmediğinden maskeleme çözümlemeyi bozmaz.
/// </summary>
internal static partial class ListingSanitizer
{
    public const string NameMask = "[AD]";
    public const string PhoneMask = "[TELEFON]";
    public const string EmailMask = "[E-POSTA]";

    public static string Mask(string text, IReadOnlySet<string> keepWords)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(keepWords);

        var masked = Email().Replace(text, EmailMask);
        masked = PhoneCandidate().Replace(masked, m => m.Value.Count(char.IsAsciiDigit) >= 10 ? PhoneMask : m.Value);
        return Word().Replace(masked, m =>
        {
            var folded = ListingText.Fold(m.Value);
            return TurkishNames.Contains(folded) && !keepWords.Contains(folded) ? NameMask : m.Value;
        });
    }

    /// <summary>
    /// Açıklamaya kopyalanacak metin: telefon ve e-posta çıkarılır (Dilim 14, G2: numara yalnızca kadroda ve sahibi isterse
    /// görünür; açıklama ise maçı gören herkese açık). Adlar organizatörün kendi yazdığı metindir, kalır; alan düzenlenebilir.
    /// </summary>
    public static string RemoveContacts(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var cleaned = Email().Replace(text, "");
        cleaned = PhoneCandidate().Replace(cleaned, m => m.Value.Count(char.IsAsciiDigit) >= 10 ? "" : m.Value);
        return Spaces().Replace(cleaned, " ").Trim();
    }

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)+")]
    private static partial Regex Email();

    // Rakamla başlayıp biten, arada boşluk, tire, nokta ve parantez olabilen dizi; 10+ rakamsa telefon. "21:00" ve "7'ye 7"
    // iki nokta ve kesme işaretinde bölünür, maskelenmez.
    [GeneratedRegex(@"\+?\(?\d[\d\s().-]{6,}\d")]
    private static partial Regex PhoneCandidate();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
