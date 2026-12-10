using Halisaha.Application.Abstractions.Listings;

namespace Halisaha.Infrastructure.Listings;

/// <summary>Model ayarlanmamış (anahtar yok): her istek 503 olur, form elle doldurulur (karar 19-2).</summary>
internal sealed class UnavailableListingParser : IListingParser
{
    public Task<ListingExtraction> ParseAsync(ListingParseInput input, CancellationToken cancellationToken) =>
        throw new ListingParserUnavailableException("No language model is configured (Ai:ApiKey is empty).");
}
