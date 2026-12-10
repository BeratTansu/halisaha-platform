using Halisaha.Application.Abstractions.Listings;
using Halisaha.Application.Queries.Venues;

namespace Halisaha.Application.Queries.Listings;

/// <summary>
/// İlan çözümlemenin tek yolu (Dilim 19): maskele → modele sor → kurallarla oku. Uç (<see cref="ParseListingHandler"/>) ve altın set
/// ölçümü (<c>eval-listings</c> komutu) aynı yoldan geçer: ölçülen şey kullanıcının gördüğü şeydir.
/// </summary>
public static class ListingPipeline
{
    /// <summary>Göreli tarihlerin ("yarın", "cuma") ve 30 gün penceresinin saati. Platform şimdilik Türkiye'de.</summary>
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    /// <exception cref="ListingParserUnavailableException">Model kullanılamıyor.</exception>
    public static async Task<ListingParseResult> RunAsync(
        IListingParser parser, string text, DateTimeOffset now, IReadOnlyList<VenueResult> activeVenues, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(activeVenues);

        var masked = ListingSanitizer.Mask(text.Trim(), VenueMatcher.AllWords(activeVenues));
        var local = TimeZoneInfo.ConvertTime(now, Zone);
        var extraction = await parser.ParseAsync(new ListingParseInput(masked, DateOnly.FromDateTime(local.DateTime)), cancellationToken);
        return ParseListingHandler.Resolve(extraction, masked, local, activeVenues) with
        {
            Description = ListingSanitizer.RemoveContacts(text.Trim()),
        };
    }
}
