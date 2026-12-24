using FluentValidation;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Commands.Me;

/// <summary>Dilim 17, K1: kendi profilin. Şekil → kim (profil) → ilçe → transaction: profil + ad birlikte.</summary>
public class UpdateProfileHandlerTests
{
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeUserQueries _users = new();
    private readonly FakeLocationQueries _locations;
    private readonly FakePlayerProfileRepository _profiles;
    private readonly FakeAccountStore _accounts;
    private readonly PlayerProfile _mertsProfile = new(Mert, Position.Midfielder, 34023);

    public UpdateProfileHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _locations = new FakeLocationQueries(_log, _unitOfWork);
        _profiles = new FakePlayerProfileRepository(_log, _unitOfWork);
        _accounts = new FakeAccountStore(_log, _unitOfWork);
        _profiles.Stored[Mert] = _mertsProfile;
    }

    private UpdateProfileHandler Handler => new(new UpdateProfileCommandValidator(), _users, _locations, _profiles, _accounts, _unitOfWork, TimeProvider.System);

    private static UpdateProfileCommand Valid(
        string first = "Mert", string last = "Kaya", Position? position = Position.Forward, PlayingSide? side = PlayingSide.Left,
        Position? secondary = Position.Midfielder, int? district = 34001) =>
        new(Mert, first, last, position, side, secondary, district);

    [Fact]
    public async Task Everything_ChangesTogether_InsideOneTransaction_NamesTrimmed()
    {
        await Handler.HandleAsync(Valid(first: "  Mert Can ", last: " Kaya  "), CancellationToken.None);

        Assert.Equal((Position.Forward, PlayingSide.Left, (Position?)Position.Midfielder, 34001),
            (_mertsProfile.PreferredPosition, _mertsProfile.Side, _mertsProfile.SecondaryPosition, _mertsProfile.PreferredDistrictId));
        Assert.Equal((Mert, "Mert Can", "Kaya"), _accounts.Name);
        Assert.Equal(
            ["locations.district_exists", "uow.begin", "profiles.get (in transaction)", "accounts.update_name (in transaction)", "uow.commit"],
            _log.Calls);
    }

    [Fact]
    public async Task TheCodeDoesNotChange()
    {
        var code = _mertsProfile.Code;

        await Handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal(code, _mertsProfile.Code);
    }

    [Theory]
    [InlineData("", "Kaya", nameof(UpdateProfileCommand.FirstName))]
    [InlineData("   ", "Kaya", nameof(UpdateProfileCommand.FirstName))]
    [InlineData("Mert", "", nameof(UpdateProfileCommand.LastName))]
    public async Task EmptyName_Is400_OnTheField_AndNothingIsWritten(string first, string last, string field)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(Valid(first, last), CancellationToken.None));

        Assert.Equal(field, Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task FiftyOneCharacterName_Is400()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(Valid(first: new string('a', 51)), CancellationToken.None));

        Assert.Equal(nameof(UpdateProfileCommand.FirstName), Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public async Task MissingNumbers_Are400_NotSilentlyZero()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Handler.HandleAsync(Valid(position: null, side: null, secondary: null, district: null), CancellationToken.None));

        Assert.Equal(
            [nameof(UpdateProfileCommand.PreferredPosition), nameof(UpdateProfileCommand.Side), nameof(UpdateProfileCommand.PreferredDistrictId)],
            exception.Errors.Select(e => e.PropertyName));
    }

    [Fact]
    public async Task NoPlayerProfile_Is403_BeforeTheDistrictIsAsked()
    {
        _users.HasPlayerProfile = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal(("profile.required", DomainErrorKind.Forbidden), (exception.Code, exception.Kind));
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task UnknownDistrict_Is400_AndNoTransactionOpens()
    {
        _locations.DistrictExists = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("profile.district_not_found", exception.Code);
        Assert.Equal(["locations.district_exists"], _log.Calls);
    }

    [Fact]
    public async Task SameSecondLine_IsTheDomainsRule_Rollback_NameNotWritten()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler.HandleAsync(Valid(secondary: Position.Forward), CancellationToken.None));

        Assert.Equal("profile.invalid_secondary_position", exception.Code);
        Assert.Null(_accounts.Name);
        Assert.Equal("uow.rollback", _log.Calls[^1]);
        Assert.Equal(Position.Midfielder, _mertsProfile.PreferredPosition);
    }

    [Fact]
    public async Task NoSecondLine_IsAllowed()
    {
        await Handler.HandleAsync(Valid(secondary: null), CancellationToken.None);

        Assert.Null(_mertsProfile.SecondaryPosition);
    }

    [Fact]
    public async Task UserGone_Is401_AndRollsBack()
    {
        _accounts.UserExists = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("auth.unauthenticated", exception.Code);
        Assert.Equal("uow.rollback", _log.Calls[^1]);
    }

    [Fact]
    public async Task EmptyActor_IsAProgrammingError() =>
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Handler.HandleAsync(Valid() with { ActorId = Guid.Empty }, CancellationToken.None));

    [Fact]
    public void Command_ToString_DoesNotRevealTheName() =>
        Assert.DoesNotContain("Kaya", Valid().ToString());
}
