using FluentValidation;
using Halisaha.Application.Commands.Venues;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Commands.Venues;

/// <summary>
/// Saha kullanım senaryolarının akışı sahte port'larla: sıra, transaction sınırı, hata önceliği ve admin işlem kaydı.
/// Gerçek UPDATE ve SQL Infrastructure testlerinde, HTTP sözleşmesi ve yetki Api testlerinde.
/// </summary>
public class VenueHandlerTests
{
    private static readonly Guid AdminId = Guid.Parse("3c9d1f7a-2b4e-4a6c-8d0f-5e7a9b1c3d24");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeLocationQueries _locations;
    private readonly FakeVenueRepository _venues;

    public VenueHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _locations = new FakeLocationQueries(_log, _unitOfWork);
        _venues = new FakeVenueRepository(_log, _unitOfWork);
    }

    // ---- oluşturma ----

    [Fact]
    public async Task Create_ChecksTheDistrictOutside_ThenAddsInsideOneTransaction()
    {
        await CreateHandler().HandleAsync(ValidCreate(), CancellationToken.None);

        Assert.Equal(["locations.district_exists", "uow.begin", "venues.add (in transaction)", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task Create_TrimsTheTextsAndPassesTheValuesToTheVenue()
    {
        await CreateHandler().HandleAsync(
            new CreateVenueCommand(AdminId, "  Arena Halısaha ", " Moda Cd. 1 ", 40.98, 29.03, 34001), CancellationToken.None);

        var venue = Assert.Single(_venues.Added);
        Assert.Equal("Arena Halısaha", venue.Name);
        Assert.Equal("Moda Cd. 1", venue.Address);
        Assert.Equal((40.98, 29.03, 34001), (venue.Latitude, venue.Longitude, venue.DistrictId));
        Assert.True(venue.IsActive);
        Assert.Equal(34001, _locations.ReceivedDistrictId);
    }

    [Fact]
    public async Task Create_MissingCoordinates_Is400_NotAVenueAtZeroZero()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateHandler().HandleAsync(
            new CreateVenueCommand(AdminId, "Arena", "Moda Cd. 1", Latitude: null, Longitude: null, 34001), CancellationToken.None));

        Assert.Equal(["Latitude", "Longitude"], exception.Errors.Select(e => e.PropertyName).Order());
        Assert.Empty(_log.Calls);
    }

    [Theory]
    [InlineData("", "Moda Cd. 1", "Name")]
    [InlineData("Arena", "  ", "Address")]
    public async Task Create_BlankTexts_Are400_AndTouchNoPort(string name, string address, string field)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateHandler().HandleAsync(
            new CreateVenueCommand(AdminId, name, address, 40.98, 29.03, 34001), CancellationToken.None));

        Assert.Equal(field, Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task Create_TooLongName_Is400()
    {
        var name = new string('a', VenueDetailsValidator.MaxNameLength + 1);

        await Assert.ThrowsAsync<ValidationException>(() => CreateHandler().HandleAsync(
            new CreateVenueCommand(AdminId, name, "Moda Cd. 1", 40.98, 29.03, 34001), CancellationToken.None));
    }

    [Fact]
    public async Task Create_UnknownDistrict_Is400_AndOpensNoTransaction()
    {
        _locations.DistrictExists = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => CreateHandler().HandleAsync(ValidCreate(), CancellationToken.None));

        Assert.Equal("venue.district_not_found", exception.Code);
        Assert.Equal(DomainErrorKind.Validation, exception.Kind); // gövdedeki referans: 404 değil 400
        Assert.Equal(["locations.district_exists"], _log.Calls);
    }

    [Fact]
    public async Task Create_CoordinatesOutOfRange_AreRejectedByTheDomain_BeforeAnyWrite()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() => CreateHandler().HandleAsync(
            new CreateVenueCommand(AdminId, "Arena", "Moda Cd. 1", 200, 29.03, 34001), CancellationToken.None));

        Assert.Equal("venue.invalid_coordinates", exception.Code);
        Assert.DoesNotContain("uow.begin", _log.Calls);
    }

    [Fact]
    public async Task Create_WritesTheAdminAuditLine_AfterTheCommit()
    {
        var logger = new ListLogger<CreateVenueHandler>();

        await CreateHandler(logger).HandleAsync(ValidCreate(), CancellationToken.None);

        var line = Assert.Single(logger.Messages);
        Assert.Contains(AdminId.ToString(), line);
        Assert.Contains("created venue", line);
    }

    [Fact]
    public async Task Create_WithoutAnActor_IsOurBug()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CreateHandler().HandleAsync(
            ValidCreate() with { ActorId = Guid.Empty }, CancellationToken.None));
    }

    // ---- güncelleme ----

    [Fact]
    public async Task Update_LoadsTheVenueInsideTheTransaction_AndChangesIt()
    {
        var venue = _venues.Seed(7);

        await UpdateHandler().HandleAsync(
            new UpdateVenueCommand(AdminId, 7, " Yeni Ad ", "Yeni Adres", 41.0, 29.1, 34002), CancellationToken.None);

        Assert.Equal(["locations.district_exists", "uow.begin", "venues.get (in transaction)", "uow.commit"], _log.Calls);
        Assert.Equal(("Yeni Ad", "Yeni Adres", 41.0, 29.1, 34002), (venue.Name, venue.Address, venue.Latitude, venue.Longitude, venue.DistrictId));
    }

    [Fact]
    public async Task Update_UnknownVenue_Is404_AndRollsBack()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() => UpdateHandler().HandleAsync(
            new UpdateVenueCommand(AdminId, 99, "Ad", "Adres", 41.0, 29.1, 34002), CancellationToken.None));

        Assert.Equal("venue.not_found", exception.Code);
        Assert.Equal(DomainErrorKind.NotFound, exception.Kind);
        Assert.Equal("uow.rollback", _log.Calls[^1]);
    }

    [Fact]
    public async Task Update_BadBodyAndUnknownVenue_TheBodyErrorWins()
    {
        _locations.DistrictExists = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => UpdateHandler().HandleAsync(
            new UpdateVenueCommand(AdminId, 99, "Ad", "Adres", 41.0, 29.1, 1), CancellationToken.None));

        // Önce gövde (400), sonra URL'deki saha (404): saha hiç aranmadı.
        Assert.Equal("venue.district_not_found", exception.Code);
        Assert.DoesNotContain("venues.get (in transaction)", _log.Calls);
    }

    [Fact]
    public async Task Update_KeepsTheActiveFlag()
    {
        var venue = _venues.Seed(7, active: false);

        await UpdateHandler().HandleAsync(
            new UpdateVenueCommand(AdminId, 7, "Ad", "Adres", 41.0, 29.1, 34002), CancellationToken.None);

        Assert.False(venue.IsActive); // güncelleme pasif sahayı açmaz; bunun için ayrı eylem var
    }

    // ---- aktiflik ----

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ChangeStatus_SetsTheRequestedState_WhateverTheCurrentOne(bool startsActive, bool requested)
    {
        var venue = _venues.Seed(7, active: startsActive);

        await StatusHandler().HandleAsync(new ChangeVenueStatusCommand(AdminId, 7, requested), CancellationToken.None);

        // İdempotent: zaten pasifi pasife almak hata değil, sonuç yine istenen hâl.
        Assert.Equal(requested, venue.IsActive);
        Assert.Equal(["uow.begin", "venues.get (in transaction)", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task ChangeStatus_UnknownVenue_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            StatusHandler().HandleAsync(new ChangeVenueStatusCommand(AdminId, 99, false), CancellationToken.None));

        Assert.Equal("venue.not_found", exception.Code);
    }

    [Fact]
    public async Task ChangeStatus_WritesTheAdminAuditLine()
    {
        _venues.Seed(7);
        var logger = new ListLogger<ChangeVenueStatusHandler>();

        await new ChangeVenueStatusHandler(_venues, _unitOfWork, logger)
            .HandleAsync(new ChangeVenueStatusCommand(AdminId, 7, false), CancellationToken.None);

        Assert.Equal($"Admin {AdminId} deactivated venue 7.", Assert.Single(logger.Messages));
    }

    // ---- sorgular ----

    [Fact]
    public async Task List_PassesTheDistrictFilterThrough()
    {
        var queries = new FakeVenueQueries();

        await new ListVenuesHandler(queries).HandleAsync(new ListVenuesQuery(34001), CancellationToken.None);

        Assert.Equal(34001, queries.ReceivedDistrictId);
    }

    [Fact]
    public async Task Get_UnknownVenue_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new GetVenueHandler(new FakeVenueQueries()).HandleAsync(new GetVenueQuery(99), CancellationToken.None));

        Assert.Equal(DomainErrorKind.NotFound, exception.Kind);
    }

    [Fact]
    public async Task Get_ExistingVenue_IsReturnedAsIs()
    {
        var result = new VenueResult(7, "Arena", "Moda Cd. 1", 40.98, 29.03, false, new LocationSummary(1, "Kadıköy"), new LocationSummary(34, "İstanbul"));

        var venue = await new GetVenueHandler(new FakeVenueQueries { Single = result })
            .HandleAsync(new GetVenueQuery(7), CancellationToken.None);

        Assert.Same(result, venue);
    }

    // ---- yardımcılar ----

    private static CreateVenueCommand ValidCreate() => new(AdminId, "Arena", "Moda Cd. 1", 40.98, 29.03, 34001);

    private CreateVenueHandler CreateHandler(ListLogger<CreateVenueHandler>? logger = null) =>
        new(new CreateVenueCommandValidator(), _locations, _venues, _unitOfWork, logger ?? new ListLogger<CreateVenueHandler>());

    private UpdateVenueHandler UpdateHandler() =>
        new(new UpdateVenueCommandValidator(), _locations, _venues, _unitOfWork, new ListLogger<UpdateVenueHandler>());

    private ChangeVenueStatusHandler StatusHandler() =>
        new(_venues, _unitOfWork, new ListLogger<ChangeVenueStatusHandler>());
}
