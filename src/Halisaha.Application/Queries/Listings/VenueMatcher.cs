using Halisaha.Application.Queries.Venues;

namespace Halisaha.Application.Queries.Listings;

/// <summary>
/// Modelin ilandan okuduğu saha adını bizim sahalarımızdan biriyle eşleştirir (karar 19-5). Model saha listesini görmez
/// (prompt kısa kalır); eşleştirme burada, test edilebilir. Kural: sahanın ayırt edici kelimelerinin HEPSİ ilandaki adda
/// geçmeli ("Kartal Arena" için "kartal" ve "arena"). Türkçe ek kabul edilir: 4+ harfli kelime için "arenada" "arena"yı
/// karşılar. "Halı", "saha", "spor" gibi genel kelimeler sayılmaz. Birden çok saha eşit derecede uyarsa hiçbiri seçilmez:
/// yanlış sahayla açılan maçtan boş bırakılıp organizatörün seçtiği alan iyidir.
/// </summary>
internal static class VenueMatcher
{
    private static readonly HashSet<string> GenericWords = new(StringComparer.Ordinal)
    {
        "hali", "saha", "sahasi", "sahalari", "spor", "tesis", "tesisi", "tesisleri", "futbol", "kompleksi", "kulubu",
    };

    public static VenueResult? Match(string rawName, IReadOnlyList<VenueResult> venues)
    {
        ArgumentNullException.ThrowIfNull(rawName);
        ArgumentNullException.ThrowIfNull(venues);

        var raw = ListingText.Words(rawName).ToList();
        if (raw.Count == 0)
        {
            return null;
        }

        var matches = venues
            .Select(venue => (Venue: venue, Words: DistinctiveWords(venue.Name)))
            .Where(v => v.Words.Count > 0 && v.Words.All(word => raw.Any(r => Covers(r, word))))
            .ToList();
        if (matches.Count == 0)
        {
            return null;
        }

        // En çok kelimesi tutan saha en özgülüdür ("Kartal Arena 2" > "Kartal Arena"). Eşitse karar verilmez.
        var best = matches.Max(m => m.Words.Count);
        var top = matches.Where(m => m.Words.Count == best).ToList();
        return top.Count == 1 ? top[0].Venue : null;
    }

    /// <summary>Saha adlarındaki bütün kelimeler; ad maskelemesinden muaf tutulur (karar 19-8).</summary>
    public static HashSet<string> AllWords(IEnumerable<VenueResult> venues) =>
        new(venues.SelectMany(v => ListingText.Words(v.Name)), StringComparer.Ordinal);

    private static List<string> DistinctiveWords(string venueName)
    {
        var words = ListingText.Words(venueName).Distinct().ToList();
        var distinctive = words.Where(w => !GenericWords.Contains(w)).ToList();
        return distinctive.Count > 0 ? distinctive : words;
    }

    private static bool Covers(string rawWord, string venueWord) =>
        rawWord == venueWord || (venueWord.Length >= 4 && rawWord.StartsWith(venueWord, StringComparison.Ordinal));
}
