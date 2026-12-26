using FluentValidation;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>
/// Maç açmanın akışı sahte port'larla: hata önceliği (şekil → kim → saha → domain), transaction sınırı ve organizatörün
/// token'dan gelmesi. Gerçek kayıt ve UTC davranışı Infrastructure ve Api testlerinde.
/// </summary>
public class CreateMatchHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mert = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeUserQueries _users = new();
    private readonly FakeVenueQueries _venues = new() { Single = Venue(active: true) };
    private readonly FakeMatchRepository _matches;
    private readonly FakeSquadRepository _squads;
    private readonly CreateMatchHandler _handler;

    public CreateMatchHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork);
        _squads = new FakeSquadRepository(_log);
        _handler = new CreateMatchHandler(
            new CreateMatchCommandValidator(), _users, _venues, _matches, _unitOfWork, new FixedTimeProvider(Now), _squads);
    }

    /// <summary>Karar 42: takım kilitlenir (iki maç "arada 2 saat" kuralını birlikte aşamaz), öteki üyelere sorulur, maç ilanda değil.</summary>
    [Fact]
    public async Task ForATeam_LocksTheTeam_AsksTheMembers_AndIsNotListed()
    {
        var squad = AddSquad(captain: Mert);

        await _handler.HandleAsync(Valid() with { SquadId = squad.Id, Tempo = Tempo.Balanced }, CancellationToken.None);

        Assert.Equal(["uow.begin", "squads.lock", "matches.add (in transaction)", "uow.commit"], _log.Calls);
        var match = Assert.Single(_matches.Added);
        Assert.Equal((squad.Id, false, Tempo.Balanced), (match.SquadId!.Value, match.IsListed, match.Tempo!.Value));
        Assert.Equal(NotificationType.SquadMatchCall, Assert.Single(match.TakeNotifications()).Type);
    }

    [Fact]
    public async Task ForATeam_WhenItAlreadyPlaysNearby_IsAConflict()
    {
        var squad = AddSquad(captain: Mert);
        _squads.MatchNear = true;

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(Valid() with { SquadId = squad.Id }, CancellationToken.None));

        Assert.Equal("squad.match_too_close", error.Code);
        Assert.Empty(_matches.Added);
    }

    [Fact]
    public async Task ForATeam_APlainMemberIsForbidden_AStrangerGetsNotFound()
    {
        var squad = AddSquad(captain: Guid.NewGuid(), Mert);
        var strangers = AddSquad(captain: Guid.NewGuid());

        async Task<string> CodeAsync(Guid squadId) => (await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(Valid() with { SquadId = squadId }, CancellationToken.None))).Code;

        Assert.Equal("squad.not_manager", await CodeAsync(squad.Id));
        Assert.Equal("squad.not_found", await CodeAsync(strangers.Id));
        Assert.Empty(_matches.Added);
    }

    private Squad AddSquad(Guid captain, Guid? member = null)
    {
        var squad = Squad.Create(captain, "Kartallar", 1, JerseyColor.Blue, tempo: null, 0, 0, Now);
        squad.JoinByLink(new SquadLink(squad.Id, Now), member ?? Guid.NewGuid(), 0, blocked: false, Now);
        _squads.Squads.Add(squad);
        return squad;
    }

    [Fact]
    public async Task Valid_AddsTheMatchInsideOneTransaction_WithTheActorAsOrganizer()
    {
        var id = await _handler.HandleAsync(Valid(), CancellationToken.None);

        Assert.Equal(["uow.begin", "matches.add (in transaction)", "uow.commit"], _log.Calls);
        var match = Assert.Single(_matches.Added);
        Assert.Equal(id, match.Id);
        Assert.Equal(Mert, match.OrganizerUserId);
        Assert.Equal(Mert, Assert.Single(match.Participations).PlayerId); // organizatör kadroda
        Assert.Equal(Now, match.CreatedAt);
        Assert.Equal(Mert, _users.ReceivedUserId);
        Assert.Equal(7, _venues.ReceivedVenueId);
    }

    [Fact]
    public async Task Guests_AreCreatedFromTheList_NamesShortened() // Dilim 17
    {
        var command = Valid() with
        {
            ExternalPlayerCount = 0,
            Guests = [new GuestInput(null, "Eren Erkul", Position.Goalkeeper), new GuestInput(null, null, null)],
        };

        await _handler.HandleAsync(command, CancellationToken.None);

        var guests = Assert.Single(_matches.Added).Guests.OrderBy(g => g.Ordinal).ToList();
        Assert.Equal([("Eren E.", (Position?)Position.Goalkeeper), (null, null)], guests.Select(g => (g.DisplayName, g.Position)));
    }

    [Fact]
    public async Task CountAndListThatDisagree_Are400_BeforeAnythingElse()
    {
        var command = Valid() with { ExternalPlayerCount = 3, Guests = [new GuestInput(null, "Eren", null)] };

        var exception = await Assert.ThrowsAsync<ValidationException>(() => _handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(nameof(CreateMatchCommand.ExternalPlayerCount), Assert.Single(exception.Errors).PropertyName);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task AnEmptyGuestEntry_Is400()
    {
        var command = Valid() with { ExternalPlayerCount = 0, Guests = [null] };

        await Assert.ThrowsAsync<ValidationException>(() => _handler.HandleAsync(command, CancellationToken.None));
    }

    [Fact]
    public void Command_ToString_HidesGuestNames() =>
        Assert.DoesNotContain("Eren", new GuestInput(null, "Eren Erkul", null).ToString());

    [Fact]
    public async Task UserWithoutProfile_Is403_AndNothingIsLookedUpOrWritten()
    {
        _users.HasPlayerProfile = false;

        var exception = await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("match.player_profile_required", exception.Code);
        Assert.Equal(DomainErrorKind.Forbidden, exception.Kind);
        Assert.Null(_venues.ReceivedVenueId);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task UnknownVenue_Is400()
    {
        _venues.Single = null;

        var exception = await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("match.venue_not_found", exception.Code);
        Assert.Equal(DomainErrorKind.Validation, exception.Kind);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task InactiveVenue_Is409()
    {
        _venues.Single = Venue(active: false);

        var exception = await Assert.ThrowsAsync<DomainException>(() => _handler.HandleAsync(Valid(), CancellationToken.None));

        Assert.Equal("match.venue_inactive", exception.Code);
        Assert.Equal(DomainErrorKind.Conflict, exception.Kind);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task DomainRules_ComeAfterWhoAndVenue_AndBeforeAnyWrite()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(Valid() with { StartsAt = Now.AddDays(31) }, CancellationToken.None));

        Assert.Equal("match.start_too_far", exception.Code);
        Assert.Equal(7, _venues.ReceivedVenueId); // saha kontrolü yapıldı
        Assert.Empty(_log.Calls);                 // transaction açılmadı
    }

    [Fact]
    public async Task MissingRequiredValues_Are400_OnTheirFields_BeforeWhoIsChecked()
    {
        _users.HasPlayerProfile = false; // şekil hatası kimlikten önce gelir

        var exception = await Assert.ThrowsAsync<ValidationException>(() => _handler.HandleAsync(
            Valid() with { Type = null, StartsAt = null, TeamSize = null }, CancellationToken.None));

        Assert.Equal(["StartsAt", "TeamSize", "Type"], exception.Errors.Select(e => e.PropertyName).Order());
        Assert.Null(_users.ReceivedUserId);
    }

    [Fact]
    public async Task UndefinedType_Is400()
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            _handler.HandleAsync(Valid() with { Type = (MatchType)99 }, CancellationToken.None));
    }

    [Fact]
    public async Task TooLongDescription_Is400_Early()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => _handler.HandleAsync(
            Valid() with { Description = new string('a', MatchRules.MaxDescriptionLength + 1) }, CancellationToken.None));

        Assert.Equal("Description", Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public void Command_ToString_DoesNotRevealTheDescription()
    {
        Assert.DoesNotContain("0555", (Valid() with { Description = "Beni ara: 0555 111 22 33" }).ToString());
    }

    private static CreateMatchCommand Valid() =>
        new(Mert, 7, MatchType.Mixed, Now.AddDays(2), 7, 2, "Kramponsuz gelmeyin."); // 7'ye 7

    private static VenueResult Venue(bool active) =>
        new(7, "Arena", "Moda Cd. 1", 40.98, 29.03, active, new LocationSummary(1, "Kadıköy"), new LocationSummary(34, "İstanbul"));
}
