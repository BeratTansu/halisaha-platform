using FluentValidation;
using Halisaha.Application.Abstractions.Listings;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Listings;
using Halisaha.Application.Queries.Venues;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Listings;

/// <summary>
/// İlan çözümlemenin kuralları (Dilim 19) sahte modelle: model ne derse desin, kanıtı ilanda olmayan, kuralı tutmayan ya da
/// tahmin gerektiren değer forma gitmez. Hata sırası: şekil → kim → günlük tavan → model.
/// </summary>
public class ParseListingHandlerTests
{
    // Perşembe 10 Aralık 2026, İstanbul 13:00.
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private const string Listing = "Yarın akşam 21:00 Kartal Arena'da 7'ye 7 karma, 3 kişi eksik. Ahmet: 0532 123 45 67";

    private readonly FakeUserQueries _users = new();
    private readonly FakeVenueQueries _venues = new() { List = [Venue(1, "Kartal Arena", 34023), Venue(2, "Yıldız Halı Saha", 34010)] };
    private readonly FakeListingParser _parser = new();
    private readonly FakeListingParseBudget _budget = new();
    private readonly ListLogger<ParseListingHandler> _logger = new();
    private DateTimeOffset _now = Now;

    private ParseListingHandler Handler => new(
        new ParseListingQueryValidator(), _users, _venues, _parser, _budget, new FixedTimeProvider(_now), _logger);

    [Fact]
    public async Task AFullListing_FillsEveryField_WithItsEvidence()
    {
        _parser.Result = Full();

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Equal(new ListingVenue(1, "Kartal Arena", 34023, 34, "Kartal Arena'da"), result.Venue);
        Assert.Equal(new ListingField<DateOnly>(new DateOnly(2026, 12, 11), "Yarın"), result.Date);
        Assert.Equal(new ListingField<TimeOnly>(new TimeOnly(21, 0), "21:00"), result.Time);
        Assert.Equal(new ListingField<MatchType>(MatchType.Mixed, "karma"), result.Type);
        Assert.Equal(new ListingField<int>(7, "7'ye 7"), result.TeamSize);
        // 19-5: 14 kişilik kadro, 3 eksik → Ahmet + 10 dışarıdan.
        Assert.Equal(new ListingGuests(10, "3 kişi eksik", 3), result.Guests);
    }

    [Fact]
    public async Task TheModel_GetsTheMaskedText_AndTodayInIstanbul()
    {
        // UTC 22:30 = İstanbul ertesi gün 01:30: "yarın" İstanbul'a göre.
        _now = new DateTimeOffset(2026, 12, 10, 22, 30, 0, TimeSpan.Zero);

        await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 11), _parser.Received!.Today);
        Assert.Equal("Yarın akşam 21:00 Kartal Arena'da 7'ye 7 karma, 3 kişi eksik. [AD]: [TELEFON]", _parser.Received.MaskedText);
    }

    [Fact]
    public async Task TheSuggestedDescription_IsTheListing_WithoutPhoneOrEmail()
    {
        const string text = "  Yarın 21:00, 3 kişi eksik. Ahmet: 0532 123 45 67, yaz: ahmet@mail.com  ";

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None);

        // G2: numara açıklamada herkese görünmesin. Ad organizatörün kendi metni, kalır.
        Assert.Equal("Yarın 21:00, 3 kişi eksik. Ahmet: , yaz:", result.Description);
    }

    [Fact]
    public async Task TheLog_HasNoListingText()
    {
        _parser.Result = Full();

        await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.NotEmpty(_logger.Messages);
        Assert.DoesNotContain(_logger.Messages, m => m.Contains("Kartal", StringComparison.Ordinal) || m.Contains("0532", StringComparison.Ordinal));
        Assert.DoesNotContain("Kartal", new ParseListingQuery(Ahmet, Listing).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AValueWithoutEvidence_OrWithInventedEvidence_IsDropped()
    {
        _parser.Result = Full() with
        {
            Time = new ExtractedValue("21:00", null),
            TeamSize = new ExtractedValue("8", "8'e 8"), // ilanda yok: uydurma
        };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.Time);
        Assert.Null(result.TeamSize);
        Assert.NotNull(result.Date);
    }

    [Fact]
    public async Task Evidence_IsCompared_IgnoringCaseAndTurkishLetters()
    {
        _parser.Result = Full() with { Venue = new ExtractedValue("Kartal Arena", "KARTAL ARENA'DA") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Equal(1, result.Venue?.Id);
    }

    [Theory]
    [InlineData("2026-12-09")] // dün
    [InlineData("2027-01-10")] // 31 gün sonra
    [InlineData("11.12.2026")] // biçim yanlış
    public async Task ADateOutsideTheWindow_IsDropped(string date)
    {
        _parser.Result = Full() with { Date = new ExtractedValue(date, "Yarın") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.Date);
    }

    [Fact]
    public async Task TheLastDayOfTheWindow_IsKept()
    {
        _parser.Result = Full() with { Date = new ExtractedValue("2027-01-09", "Yarın") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Equal(new DateOnly(2027, 1, 9), result.Date?.Value);
    }

    [Theory]
    [InlineData("21:15")] // formda yarım saatlik adımlar
    [InlineData("akşam")]
    [InlineData("25:00")]
    public async Task ATimeTheFormCannotShow_IsDropped(string time)
    {
        _parser.Result = Full() with { Time = new ExtractedValue(time, "21:00") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.Time);
    }

    [Fact]
    public async Task APastTimeToday_IsDropped_ButTheDateStays()
    {
        _parser.Result = Full() with { Date = new ExtractedValue("2026-12-10", "Yarın"), Time = new ExtractedValue("12:30", "21:00") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 10), result.Date?.Value);
        Assert.Null(result.Time);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("12")]
    [InlineData("yedi")]
    public async Task ATeamSizeOutOfRange_IsDropped(string size)
    {
        _parser.Result = Full() with { TeamSize = new ExtractedValue(size, "7'ye 7") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.TeamSize);
        Assert.Null(result.Guests); // kaça kaç olmadan eksikten hesap yapılamaz
    }

    [Fact]
    public async Task AnUnknownType_IsDropped()
    {
        _parser.Result = Full() with { Type = new ExtractedValue("friendly", "karma") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.Type);
        Assert.Null(result.Guests);
    }

    [Fact]
    public async Task MissingPlayers_InAMatchWithAnOpponent_CountOnlyOurTeam()
    {
        const string text = "Rakipli 7'ye 7, 3 kişi eksik";
        _parser.Result = new ListingExtraction(
            Type: new ExtractedValue("opponent", "Rakipli"),
            TeamSize: new ExtractedValue("7", "7'ye 7"),
            MissingCount: new ExtractedValue("3", "3 kişi eksik"));

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None);

        Assert.Equal(new ListingGuests(3, "3 kişi eksik", 3), result.Guests); // 7 − Ahmet − 3
    }

    [Fact]
    public async Task AnExplicitCount_IsUsed_WhenThereIsNoMissingCount()
    {
        const string text = "7'ye 7 karma, ben + 2 arkadaşım geliyoruz";
        _parser.Result = new ListingExtraction(GuestCount: new ExtractedValue("2", "ben + 2 arkadaşım"));

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None);

        Assert.Equal(new ListingGuests(2, "ben + 2 arkadaşım", null), result.Guests);
    }

    [Fact]
    public async Task TwoCountsThatAgree_AreKept_AndTwoThatConflict_AreDropped()
    {
        const string text = "7'ye 7 karma, 3 kişi eksik, ben + 2 arkadaşım";
        var agreeing = Full() with { GuestCount = new ExtractedValue("10", "3 kişi eksik") };
        var conflicting = Full() with { GuestCount = new ExtractedValue("2", "ben + 2 arkadaşım") };

        _parser.Result = agreeing with
        {
            Venue = null, Date = null, Time = null,
            Type = new ExtractedValue("mixed", "karma"), TeamSize = new ExtractedValue("7", "7'ye 7"),
        };
        Assert.Equal(10, (await Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None)).Guests?.Count);

        _parser.Result = conflicting with { Venue = null, Date = null, Time = null };
        Assert.Null((await Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None)).Guests);
    }

    [Theory]
    [InlineData("14")] // 7'ye 7 karmada en fazla 13 eksik olabilir (Ahmet kadroda)
    [InlineData("-1")]
    public async Task AMissingCountThatDoesNotFit_IsDropped(string missing)
    {
        _parser.Result = Full() with { MissingCount = new ExtractedValue(missing, "3 kişi eksik") };

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.Guests);
    }

    [Fact]
    public async Task AnExplicitCountThatDoesNotFit_IsDropped()
    {
        const string text = "7'ye 7 karma, ben + 14 kişi";
        _parser.Result = new ListingExtraction(
            Type: new ExtractedValue("mixed", "karma"), TeamSize: new ExtractedValue("7", "7'ye 7"),
            GuestCount: new ExtractedValue("14", "ben + 14 kişi"));

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None);

        Assert.Null(result.Guests);
    }

    [Fact]
    public async Task AnUnknownVenue_IsLeftForTheOrganizer()
    {
        _parser.Result = Full() with { Venue = new ExtractedValue("Kartal", "Kartal") };
        _venues.List = [Venue(1, "Kartal Arena", 34023)];

        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None);

        Assert.Null(result.Venue);
        Assert.Equal("Kartal", result.UnmatchedVenue); // organizatöre neden "Seç" dendiği söylenir
        Assert.Null(_venues.ReceivedDistrictId); // bütün aktif sahalar arasında arandı
    }

    [Fact]
    public async Task UnmatchedVenue_IsEmpty_WhenTheVenueIsFound_OrNotInTheListing_OrInvented()
    {
        _parser.Result = Full();
        Assert.Null((await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None)).UnmatchedVenue);

        _parser.Result = Full() with { Venue = null };
        Assert.Null((await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None)).UnmatchedVenue);

        _parser.Result = Full() with { Venue = new ExtractedValue("Maltepe Sahil", "Maltepe Sahil'de") }; // ilanda yok
        Assert.Null((await Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None)).UnmatchedVenue);
    }

    [Fact]
    public async Task AnEmptyExtraction_FillsNothing()
    {
        var result = await Handler.HandleAsync(new ParseListingQuery(Ahmet, "selam"), CancellationToken.None);

        Assert.Equal(new ListingParseResult(null, null, null, null, null, null) { Description = "selam" }, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task AnEmptyText_Is400_AndCostsNothing(string? text)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None));

        Assert.Equal(0, _parser.Calls);
    }

    [Fact]
    public async Task AText_LongerThanADescription_Is400()
    {
        var text = new string('a', 501);

        await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(new ParseListingQuery(Ahmet, text), CancellationToken.None));
        // 500 + kenar boşlukları geçer (açıklama gibi kırpılır).
        await Handler.HandleAsync(new ParseListingQuery(Ahmet, "  " + new string('a', 500) + "  "), CancellationToken.None);
    }

    [Fact]
    public async Task WithoutAPlayerProfile_Is403_AndCostsNothing()
    {
        _users.HasPlayerProfile = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None));

        Assert.Equal(("match.player_profile_required", DomainErrorKind.Forbidden), (exception.Code, exception.Kind));
        Assert.Equal(0, _parser.Calls);
    }

    [Fact]
    public async Task WhenTheDailyLimitIsUsedUp_Is503_AndTheModelIsNotCalled()
    {
        _budget.Exhausted = true;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None));

        Assert.Equal(("ai.unavailable", DomainErrorKind.Unavailable), (exception.Code, exception.Kind));
        Assert.Equal(0, _parser.Calls);
    }

    [Fact]
    public async Task WhenTheModelIsUnavailable_Is503()
    {
        _parser.Unavailable = true;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(new ParseListingQuery(Ahmet, Listing), CancellationToken.None));

        Assert.Equal(("ai.unavailable", DomainErrorKind.Unavailable), (exception.Code, exception.Kind));
    }

    private static ListingExtraction Full() => new(
        Date: new ExtractedValue("2026-12-11", "Yarın"),
        Time: new ExtractedValue("21:00", "21:00"),
        Venue: new ExtractedValue("Kartal Arena", "Kartal Arena'da"),
        Type: new ExtractedValue("mixed", "karma"),
        TeamSize: new ExtractedValue("7", "7'ye 7"),
        MissingCount: new ExtractedValue("3", "3 kişi eksik"));

    private static VenueResult Venue(int id, string name, int districtId) =>
        new(id, name, "Adres", 41, 29, true, new LocationSummary(districtId, "İlçe"), new LocationSummary(34, "İstanbul"));
}
