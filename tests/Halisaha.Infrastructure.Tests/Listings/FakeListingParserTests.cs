using Halisaha.Application.Abstractions.Listings;
using Halisaha.Infrastructure.Listings;

namespace Halisaha.Infrastructure.Tests.Listings;

/// <summary>Development taklidi (karar 19-11): e2e'nin dayandığı birkaç kalıp. Gerçek modelin doğruluğu bununla ölçülmez.</summary>
public class FakeListingParserTests
{
    private static readonly DateOnly Thursday = new(2026, 12, 10);

    [Fact]
    public async Task TheUsualListing_IsRead_WithEvidence()
    {
        var result = await new FakeListingParser().ParseAsync(
            new ListingParseInput("Yarın 21:00 Kartal Arena'da 7'ye 7 karma, 3 kişi eksik", Thursday), CancellationToken.None);

        Assert.Equal(new ExtractedValue("2026-12-11", "Yarın"), result.Date);
        Assert.Equal(new ExtractedValue("21:00", "21:00"), result.Time);
        Assert.Equal(new ExtractedValue("Kartal Arena", "Kartal Arena'da"), result.Venue);
        Assert.Equal(new ExtractedValue("mixed", "karma"), result.Type);
        Assert.Equal(new ExtractedValue("7", "7'ye 7"), result.TeamSize);
        Assert.Equal(new ExtractedValue("3", "3 kişi eksik"), result.MissingCount);
        Assert.Null(result.GuestCount);
    }

    [Theory]
    [InlineData("cumartesi maç", "2026-12-12")]
    [InlineData("Cuma akşamı", "2026-12-11")]
    [InlineData("perşembe 20.30", "2026-12-10")]
    public async Task Weekdays_AreTheNextSuchDay(string text, string expected)
    {
        var result = await new FakeListingParser().ParseAsync(new ListingParseInput(text, Thursday), CancellationToken.None);

        Assert.Equal(expected, result.Date?.Value);
    }

    [Fact]
    public async Task AnOpponentMatch_AndExplicitGuests_AreRead()
    {
        var result = await new FakeListingParser().ParseAsync(
            new ListingParseInput("Rakip takım arıyoruz, 6'ya 6, ben + 2 geliyoruz, 9.30", Thursday), CancellationToken.None);

        Assert.Equal("opponent", result.Type?.Value);
        Assert.Equal("6", result.TeamSize?.Value);
        Assert.Equal("2", result.GuestCount?.Value);
        Assert.Equal("09:30", result.Time?.Value);
    }
}
