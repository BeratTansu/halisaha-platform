using Halisaha.Application.Abstractions.Listings;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Dil modelinin sahtesi (Dilim 19): ne döneceği testte verilir, modele ne gittiği kaydedilir.</summary>
public sealed class FakeListingParser : IListingParser
{
    public ListingExtraction Result { get; set; } = new();

    public bool Unavailable { get; set; }

    public ListingParseInput? Received { get; private set; }

    public int Calls { get; private set; }

    public Task<ListingExtraction> ParseAsync(ListingParseInput input, CancellationToken cancellationToken)
    {
        Calls++;
        Received = input;
        if (Unavailable)
        {
            throw new ListingParserUnavailableException("test: model down");
        }

        return Task.FromResult(Result);
    }
}

public sealed class FakeListingParseBudget : IListingParseBudget
{
    public bool Exhausted { get; set; }

    public bool TryConsume() => !Exhausted;
}
