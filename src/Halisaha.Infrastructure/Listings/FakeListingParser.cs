using System.Globalization;
using System.Text.RegularExpressions;
using Halisaha.Application.Abstractions.Listings;

namespace Halisaha.Infrastructure.Listings;

/// <summary>
/// GERÇEK MODEL DEĞİL. Yalnızca Development'ta açılabilen kurallı taklit (karar 19-11): tarayıcı e2e'si, Postman koleksiyonu ve
/// anahtarsız deneme için. Birkaç kalıbı tanır ("yarın", "21:00", "7'ye 7", "karma", "3 kişi eksik", "ben + 2", "X Arena'da")
/// ve gerçek model gibi değer + kanıt döner; kuralları yine handler uygular. Doğruluk ölçümü bununla yapılmaz (altın set gerçek modelle).
/// </summary>
internal sealed partial class FakeListingParser : IListingParser
{
    private static readonly string[] Weekdays = ["pazar", "pazartesi", "salı", "çarşamba", "perşembe", "cuma", "cumartesi"];

    public Task<ListingExtraction> ParseAsync(ListingParseInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = input.MaskedText;
        return Task.FromResult(new ListingExtraction(
            Date: DateOf(text, input.Today),
            Time: Take(TimePattern().Match(text), m => $"{int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture):00}:{m.Groups[2].Value}"),
            Venue: Take(VenuePattern().Match(text), m => m.Groups[1].Value),
            Type: Take(MixedPattern().Match(text), _ => "mixed") ?? Take(OpponentPattern().Match(text), _ => "opponent"),
            TeamSize: Take(SizePattern().Match(text), m => m.Groups[1].Value),
            GuestCount: Take(GuestPattern().Match(text), m => m.Groups[1].Value),
            MissingCount: Take(MissingPattern().Match(text), m => m.Groups[1].Value)));
    }

    private static ExtractedValue? DateOf(string text, DateOnly today)
    {
        var lower = text.ToLower(CultureInfo.GetCultureInfo("tr-TR"));
        foreach (var (word, offset) in new[] { ("bugün", 0), ("yarın", 1) })
        {
            var at = lower.IndexOf(word, StringComparison.Ordinal);
            if (at >= 0)
            {
                return new ExtractedValue(today.AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), text.Substring(at, word.Length));
            }
        }

        // En uzun gün adı önce: "cumartesi" "cuma"yı, "pazartesi" "pazar"ı içerir.
        foreach (var (word, day) in Weekdays.Select((w, i) => (w, (DayOfWeek)i)).OrderByDescending(x => x.w.Length))
        {
            var match = Regex.Match(lower, $@"\b{word}\b");
            if (match.Success)
            {
                var days = ((int)day - (int)today.DayOfWeek + 7) % 7;
                return new ExtractedValue(today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), text.Substring(match.Index, word.Length));
            }
        }

        return null;
    }

    private static ExtractedValue? Take(Match match, Func<Match, string> value) =>
        match.Success ? new ExtractedValue(value(match), match.Value) : null;

    [GeneratedRegex(@"\b([01]?\d|2[0-3])[:.]([0-5]\d)\b")]
    private static partial Regex TimePattern();

    [GeneratedRegex(@"((?:\p{Lu}[\p{L}\d]*\s){0,3}\p{Lu}[\p{L}\d]*)['’](?:da|de|ta|te)\b")]
    private static partial Regex VenuePattern();

    [GeneratedRegex(@"(?i)\bkarma\b")]
    private static partial Regex MixedPattern();

    [GeneratedRegex(@"(?i)\brakip")]
    private static partial Regex OpponentPattern();

    [GeneratedRegex(@"(\d{1,2})\s*['’]?\s*(?:ye|ya|e|a)\s+\1\b")]
    private static partial Regex SizePattern();

    [GeneratedRegex(@"(?i)ben\s*\+\s*(\d{1,2})")]
    private static partial Regex GuestPattern();

    [GeneratedRegex(@"(?i)(\d{1,2})\s+kişi\s+(?:eksik|lazım)")]
    private static partial Regex MissingPattern();
}
