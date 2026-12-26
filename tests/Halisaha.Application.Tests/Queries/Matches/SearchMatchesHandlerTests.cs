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

    [Fact]
    public async Task AGuest_GivesTheAreaHimself_AndNothingPersonalIsAsked()
    {
        await HandleAsync(Query() with { ActorId = null, DistrictId = 7 });
        Assert.Equal((new InDistrict(7), Guid.Empty), (_matches.ReceivedCriteria!.Area, _matches.ReceivedCriteria.ViewerId));

        var exception = await Assert.ThrowsAsync<DomainException>(() => HandleAsync(Query() with { ActorId = null }));
        Assert.Equal("match.search_area_required", exception.Code);
        Assert.Null(_users.ReceivedUserId);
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

    // ---- gün çipleri (Dilim 34) ----

    [Fact]
    public async Task ADay_IsSearchedFromMidnightToMidnight_InTurkishTime()
    {
        await HandleAsync(Query() with { Day = new DateOnly(2026, 12, 3) });

        Assert.Equal(new DateTimeOffset(2026, 12, 2, 21, 0, 0, TimeSpan.Zero), _matches.ReceivedCriteria!.From);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 21, 0, 0, TimeSpan.Zero), _matches.ReceivedCriteria.Until);
        Assert.Equal(TimeSpan.Zero, _matches.ReceivedCriteria.From!.Value.Offset); // timestamptz yalnızca UTC kabul eder
    }

    [Fact]
    public async Task WithoutADay_NothingIsFiltered()
    {
        await HandleAsync(Query());

        Assert.Null(_matches.ReceivedCriteria!.From);
        Assert.Null(_matches.ReceivedCriteria.Until);
    }

    [Theory] // şu an 2 Aralık 21:00 (Türkiye)
    [InlineData("2026-12-02", true)]
    [InlineData("2027-01-01", true)] // 30 gün sonra
    [InlineData("2026-12-01", false)]
    [InlineData("2027-01-02", false)]
    [InlineData("9999-12-31", false)] // ertesi günü yok: taşma değil 400
    public async Task TheDay_IsTodayOrWithinTheNext30Days(string day, bool accepted)
    {
        var act = () => HandleAsync(Query() with { Day = DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture) });

        if (accepted)
        {
            await act();
            return;
        }

        Assert.Equal("day", Assert.Single((await Assert.ThrowsAsync<ValidationException>(act)).Errors).PropertyName);
        Assert.Null(_matches.ReceivedCriteria);
    }

    [Fact]
    public async Task Days_AddUpTheStartsOfEachTurkishDay_WhateverDayIsChosen()
    {
        _matches.Starts.AddRange([
            new MatchStartCount(new DateTimeOffset(2026, 12, 2, 21, 0, 0, TimeSpan.Zero), 1, 4),   // 3 Aralık 00:00
            new MatchStartCount(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero), 2, 5),   // 3 Aralık 20:00
            new MatchStartCount(new DateTimeOffset(2026, 12, 2, 20, 30, 0, TimeSpan.Zero), 1, 2)]); // 2 Aralık 23:30

        var result = await HandleAsync(Query() with { Day = new DateOnly(2026, 12, 5) });

        Assert.Equal([new MatchDayCount(new DateOnly(2026, 12, 2), 1, 2), new MatchDayCount(new DateOnly(2026, 12, 3), 3, 9)], result.Days);
        // Yedi gün: 2–8 Aralık, Türkiye'de 9 Aralık 00:00'a kadar.
        Assert.Equal((new InDistrict(42), Now, new DateTimeOffset(2026, 12, 8, 21, 0, 0, TimeSpan.Zero)), _matches.ReceivedCount);
    }

    // ---- yakın ilçeler (Dilim 34) ----

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public async Task AShortDistrictList_BringsTheNeighbours(int inDistrict, bool expected)
    {
        _matches.Centre = new DistrictCentre(40.98, 29.05);
        _matches.SearchRows.AddRange(Enumerable.Range(0, inDistrict).Select(_ => Row()));
        _matches.NearbyRows.Add(Row() with { DistanceKm = 4.2 });

        var result = await HandleAsync(Query() with { Day = new DateOnly(2026, 12, 3) });

        Assert.Equal(expected, result.Nearby is not null);
        if (expected)
        {
            Assert.Equal(NearbyScope.Near, result.Nearby!.Scope);
            Assert.Null(Assert.Single(result.Nearby.Items).DistanceKm); // ilçenin ortasına uzaklık, kullanıcıya değil
            Assert.Equal(new AroundDistrict(42, _matches.Centre, 25), _matches.NearbyCriteria!.Area);
            // Seçili gün çevrede de geçerli.
            Assert.Equal((_matches.ReceivedCriteria!.From, _matches.ReceivedCriteria.Until), (_matches.NearbyCriteria.From, _matches.NearbyCriteria.Until));
            Assert.Equal((0, 5, Mert), (_matches.NearbyCriteria.Skip, _matches.NearbyCriteria.Take, _matches.NearbyCriteria.ViewerId));
        }
    }

    [Fact]
    public async Task ADistrictWithoutAVenue_LooksAtItsProvince()
    {
        _matches.NearbyRows.Add(Row());

        var result = await HandleAsync(Query());

        Assert.Equal(NearbyScope.Province, result.Nearby!.Scope);
        Assert.Equal(new RestOfProvince(42), _matches.NearbyCriteria!.Area);
    }

    [Fact]
    public async Task NoNeighbours_IsNull_NotAnEmptyHeading() =>
        Assert.Null((await HandleAsync(Query())).Nearby);

    [Fact]
    public async Task NearALocation_TheNeighboursAreAlreadyInTheList()
    {
        _matches.NearbyRows.Add(Row());

        var result = await HandleAsync(Query() with { Latitude = 40.98, Longitude = 29.03 });

        Assert.Null(result.Nearby);
        Assert.NotNull(result.Days);
        Assert.Null(_matches.NearbyCriteria);
    }

    [Fact]
    public async Task LaterPages_CarryNeitherDaysNorNeighbours()
    {
        _matches.NearbyRows.Add(Row());

        var result = await HandleAsync(Query() with { Page = 2 });

        Assert.Null(result.Days);
        Assert.Null(result.Nearby);
        Assert.Null(_matches.ReceivedCount);
    }

    private Task<MatchSearchResult> HandleAsync(SearchMatchesQuery query) => _handler.HandleAsync(query, CancellationToken.None);

    private static SearchMatchesQuery Query() => new(Mert, null, null, null, null, null, null);

    private static MatchSearchRow Row() =>
        new(Guid.NewGuid(), MatchType.Mixed, Now.AddDays(1), 10, 0, 1, 7, "Arena", "Kadıköy", null,
            new MatchViewerRow(false, false, null, null, false));
}
