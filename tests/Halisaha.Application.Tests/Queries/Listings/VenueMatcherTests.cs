using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Listings;
using Halisaha.Application.Queries.Venues;

namespace Halisaha.Application.Tests.Queries.Listings;

/// <summary>Karar 19-5: model ham adı verir, eşleştirmeyi sunucu yapar. Emin değilse seçmez.</summary>
public class VenueMatcherTests
{
    private static readonly VenueResult KartalArena = Venue(1, "Kartal Arena");
    private static readonly VenueResult KartalArena2 = Venue(2, "Kartal Arena 2");
    private static readonly VenueResult Yildiz = Venue(3, "Yıldız Halı Saha");
    private static readonly VenueResult Burdur = Venue(4, "Burdur Merkez Spor Tesisi");

    [Theory]
    [InlineData("Kartal Arena")]
    [InlineData("kartal arenada")]
    [InlineData("KARTAL ARENA'DA")]
    public void TheNameWithASuffixOrOtherCase_Matches(string raw) =>
        Assert.Equal(1, VenueMatcher.Match(raw, [KartalArena, Yildiz])?.Id);

    [Fact]
    public void GenericWords_AreNotNeeded() =>
        Assert.Equal(3, VenueMatcher.Match("Yıldız'da", [KartalArena, Yildiz])?.Id);

    [Fact]
    public void AllDistinctiveWords_AreNeeded() =>
        Assert.Null(VenueMatcher.Match("Burdur halı saha", [Burdur]));

    [Fact]
    public void TheMoreSpecificVenue_Wins() =>
        Assert.Equal(2, VenueMatcher.Match("Kartal Arena 2", [KartalArena, KartalArena2])?.Id);

    [Fact]
    public void ATie_SelectsNothing()
    {
        var twin = Venue(9, "Arena Kartal");

        Assert.Null(VenueMatcher.Match("Kartal Arena", [KartalArena, twin]));
    }

    [Fact]
    public void AnUnknownName_SelectsNothing() =>
        Assert.Null(VenueMatcher.Match("Maltepe Sahil", [KartalArena, Yildiz]));

    [Fact]
    public void AShortVenueWord_NeedsTheWholeWord()
    {
        // 3 harfli kelimede ek kabul edilmez: "ece" "eceabat"ı karşılamaz.
        var ece = Venue(5, "Ece Saha");

        Assert.Null(VenueMatcher.Match("Eceabat", [ece]));
    }

    private static VenueResult Venue(int id, string name) =>
        new(id, name, "Adres", 41, 29, true, new LocationSummary(34023, "Kadıköy"), new LocationSummary(34, "İstanbul"));
}
