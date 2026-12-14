using FluentValidation;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>
/// Aramanın SQL'den önceki ve sonraki kısmı: şekil, bölgenin seçimi (konum > ilçe > profil ilçesi), sayfa → Skip/Take,
/// "sonraki sayfa var mı" ve eksik oyuncu hesabı. Filtre ve mesafe gerçek PostgreSQL'de (MatchSearchTests).
/// </summary>
public class SearchMatchesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly FakeUserQueries _users = new() { PreferredDistrictId = 42 };
    private readonly FakeMatchQueries _matches = new();
    private readonly SearchMatchesHandler _handler;

    public SearchMatchesHandlerTests() =>
        _handler = new SearchMatchesHandler(new SearchMatchesQueryValidator(), _users, _matches, new FakeFriendStore(new CallLog()), new FixedTimeProvider(Now));

    // ---- bölge ----

    [Fact]
    public async Task Location_SearchesNearIt_WithTheDefaultRadius_AndNeverLooksAtTheProfile()
    {
        await HandleAsync(Query() with { Latitude = 40.98, Longitude = 29.03 });

        Assert.Equal(new NearPoint(40.98, 29.03, MatchSearchLimits.DefaultRadiusKm), _matches.ReceivedCriteria!.Area);
        Assert.Null(_users.ReceivedUserId);
        Assert.Equal(Now, _matches.ReceivedCriteria.Now);
    }

    [Fact]
    public async Task District_SearchesThatDistrict()
    {
        await HandleAsync(Query() with { DistrictId = 7 });

        Assert.Equal(new InDistrict(7), _matches.ReceivedCriteria!.Area);
        Assert.Null(_users.ReceivedUserId);
    }

    [Fact]
    public async Task NoArea_FallsBackToTheActorsProfileDistrict()
    {
        await HandleAsync(Query());

        Assert.Equal(new InDistrict(42), _matches.ReceivedCriteria!.Area);
        Assert.Equal(Mert, _users.ReceivedUserId);
    }

    [Fact]
    public async Task NoArea_AndNoProfile_Is400()
    {
        _users.PreferredDistrictId = null;

        var exception = await Assert.ThrowsAsync<DomainException>(() => HandleAsync(Query()));

        Assert.Equal("match.search_area_required", exception.Code);
        Assert.Equal(DomainErrorKind.Validation, exception.Kind);
        Assert.Null(_matches.ReceivedCriteria);
    }

    // ---- şekil ----

    public static TheoryData<SearchMatchesQuery, string> BadShapes => new()
    {
        { Query() with { Latitude = 40.98 }, "Longitude" },                                       // yarım konum
        { Query() with { Longitude = 29.03 }, "Latitude" },
        { Query() with { Latitude = 91, Longitude = 29.03 }, "Latitude" },
        { Query() with { Latitude = 40.98, Longitude = 181 }, "Longitude" },
        { Query() with { RadiusKm = 5 }, "RadiusKm" },                                            // konumsuz yarıçap
        { Query() with { Latitude = 40.98, Longitude = 29.03, RadiusKm = 0 }, "RadiusKm" },
        { Query() with { Latitude = 40.98, Longitude = 29.03, RadiusKm = 50.1 }, "RadiusKm" },
        { Query() with { Latitude = 40.98, Longitude = 29.03, DistrictId = 7 }, "DistrictId" },   // ikisi birden
        { Query() with { DistrictId = 0 }, "DistrictId" },
        { Query() with { Page = 0 }, "Page" },
        { Query() with { Page = MatchSearchLimits.MaxPage + 1 }, "Page" },
        { Query() with { PageSize = 0 }, "PageSize" },
        { Query() with { PageSize = 51 }, "PageSize" },
    };

    [Theory]
    [MemberData(nameof(BadShapes))]
    public async Task BadShape_Is400_OnThatField_BeforeAnyLookup(SearchMatchesQuery query, string field)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => HandleAsync(query));

        Assert.Equal(field, Assert.Single(exception.Errors).PropertyName);
        Assert.Null(_users.ReceivedUserId);
        Assert.Null(_matches.ReceivedCriteria);
    }

    [Fact]
    public async Task Limits_AreAccepted()
    {
        await HandleAsync(Query() with { Latitude = -90, Longitude = 180, RadiusKm = 50, Page = MatchSearchLimits.MaxPage, PageSize = 50 });

        Assert.Equal(((MatchSearchLimits.MaxPage - 1) * 50, 51), (_matches.ReceivedCriteria!.Skip, _matches.ReceivedCriteria.Take));
    }

    // ---- sayfalama ve sonuç ----

    [Fact]
    public async Task Defaults_AreTheFirstPageOf20_AskingForOneExtraRow()
    {
        var result = await HandleAsync(Query());

        Assert.Equal((0, 21), (_matches.ReceivedCriteria!.Skip, _matches.ReceivedCriteria.Take));
        Assert.Equal((1, 20, false), (result.Page, result.PageSize, result.HasMore));
    }

    [Fact]
    public async Task TheExtraRow_MeansThereIsAnotherPage_AndIsNotReturned()
    {
        _matches.SearchRows.AddRange(Enumerable.Range(0, 3).Select(_ => Row()));

        var result = await HandleAsync(Query() with { Page = 2, PageSize = 2 });

        Assert.Equal((2, 3), (_matches.ReceivedCriteria!.Skip, _matches.ReceivedCriteria.Take));
        Assert.Equal(2, result.Items.Count);
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task ExactlyOnePage_HasNoMore()
    {
        _matches.SearchRows.AddRange([Row(), Row()]);

        var result = await HandleAsync(Query() with { PageSize = 2 });

        Assert.Equal((2, false), (result.Items.Count, result.HasMore));
    }

    [Fact]
    public async Task Items_GetMissingPlayers_AndADistanceRoundedTo100Metres()
    {
        _matches.SearchRows.Add(Row() with { Capacity = 14, ExternalPlayerCount = 2, RosterCount = 3, DistanceKm = 2.3456 });

        var item = Assert.Single((await HandleAsync(Query())).Items);

        Assert.Equal((9, 2.3), (item.MissingPlayers, item.DistanceKm));
    }

    [Theory] // Dilim 13, karar 2B: rozet. Reddedilen ve ilişkisiz: rozet yok.
    [InlineData(true, true, null, false, ViewerRelation.Organizer)]
    [InlineData(false, true, null, false, ViewerRelation.Participant)]
    [InlineData(false, false, RequestType.Invitation, false, ViewerRelation.Invited)]
    [InlineData(false, false, RequestType.Application, true, ViewerRelation.Applicant)]
    [InlineData(false, false, null, true, null)]
    [InlineData(false, false, null, false, null)]
    public async Task Items_CarryMyStatus(bool organizer, bool participant, RequestType? pending, bool rejected, ViewerRelation? expected)
    {
        var viewer = new MatchViewerRow(organizer, participant, pending is null ? null : Guid.NewGuid(), pending, rejected);
        _matches.SearchRows.Add(Row() with { Viewer = viewer });

        Assert.Equal(expected, Assert.Single((await HandleAsync(Query())).Items).MyStatus);
    }

    [Fact]
    public async Task TheSearcher_IsTheViewerOfEveryRow()
    {
        await HandleAsync(Query());

        Assert.Equal(Mert, _matches.ReceivedCriteria!.ViewerId);
    }

    [Fact]
    public void Query_ToString_DoesNotRevealTheLocation()
    {
        var text = (Query() with { Latitude = 40.987654, Longitude = 29.012345 }).ToString()
            + new NearPoint(40.987654, 29.012345, 10).ToString();

        Assert.DoesNotContain("40.98", text);
        Assert.DoesNotContain("29.01", text);
        Assert.DoesNotContain("40,98", text);
    }

    private Task<MatchSearchResult> HandleAsync(SearchMatchesQuery query) => _handler.HandleAsync(query, CancellationToken.None);

    private static SearchMatchesQuery Query() => new(Mert, null, null, null, null, null, null);

    private static MatchSearchRow Row() =>
        new(Guid.NewGuid(), MatchType.Mixed, Now.AddDays(1), 10, 0, 1, 7, "Arena", "Kadıköy", null,
            new MatchViewerRow(false, false, null, null, false));
}
