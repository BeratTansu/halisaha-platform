using FluentValidation;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>Maçı düzenle (Dilim 38): önce kim ve ne zaman, saha yalnızca değiştiyse sorulur, bekleyenler haber alır.</summary>
public sealed class EditMatchHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchRequestRepository _requests;
    private readonly FakeVenueQueries _venues = new();
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 14, 2, null, Now.AddDays(-1));

    public EditMatchHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _requests = new FakeMatchRequestRepository(_log, _unitOfWork);
    }

    private Task EditAsync(Guid actor, int venueId = 7, DateTimeOffset? startsAt = null) =>
        new EditMatchHandler(new EditMatchCommandValidator(), _venues, _matches, _requests, _unitOfWork, new FixedTimeProvider(Now), new FakeSquadRepository()).HandleAsync(
            new EditMatchCommand(actor, _match.Id, venueId, startsAt ?? _match.StartsAt.AddHours(1), null, null), CancellationToken.None);

    [Fact]
    public async Task ThePendingPlayerHears_AndTheUnchangedVenueIsNotAsked()
    {
        _requests.Stored.Add(RequestPolicy.Apply(_match, Mert, [], Now));
        _match.TakeNotifications();

        await EditAsync(Ahmet);

        var news = Assert.Single(_match.TakeNotifications());
        Assert.Equal((NotificationType.MatchChanged, Mert), (news.Type, news.RecipientUserId));
        Assert.Null(_venues.ReceivedVenueId); // sahası sonradan kapanan maçın saati de değişebilsin
        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "uow.commit"], _log.Calls.Where(c => !c.StartsWith("requests", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AnUnknownVenue_Is400_ButSomeoneElseGets403First()
    {
        var unknown = await Assert.ThrowsAsync<DomainException>(() => EditAsync(Ahmet, venueId: 99));
        var stranger = await Assert.ThrowsAsync<DomainException>(() => EditAsync(Mert, venueId: 99));

        Assert.Equal(("match.venue_not_found", "match.not_organizer"), (unknown.Code, stranger.Code));
        Assert.Equal(7, _match.VenueId);
    }

    [Fact]
    public async Task WithoutAStartTime_Is400_BeforeTheLock()
    {
        var handler = new EditMatchHandler(new EditMatchCommandValidator(), _venues, _matches, _requests, _unitOfWork, new FixedTimeProvider(Now), new FakeSquadRepository());

        await Assert.ThrowsAsync<ValidationException>(() =>
            handler.HandleAsync(new EditMatchCommand(Ahmet, _match.Id, 7, null, null, null), CancellationToken.None));

        Assert.Empty(_log.Calls);
    }
}
