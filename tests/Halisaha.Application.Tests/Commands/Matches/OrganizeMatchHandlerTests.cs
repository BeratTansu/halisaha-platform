using FluentValidation;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>Ayrılma, iptal ve kapasite: hepsi kilit → domain → commit; şekil hatası kilitten önce.</summary>
public class OrganizeMatchHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 14, 2, null, Now.AddDays(-1));
    private readonly FixedTimeProvider _clock = new(Now);

    public OrganizeMatchHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        var request = RequestPolicy.Apply(_match, Mert, [], Now.AddHours(-2));
        RequestPolicy.Accept(_match, request, Ahmet, Now.AddHours(-1)); // Mert kadroda
    }

    [Fact]
    public async Task Leave_RemovesThePlayer_InsideTheLockedTransaction()
    {
        await new LeaveMatchHandler(_matches, _unitOfWork, _clock).HandleAsync(new LeaveMatchCommand(Mert, _match.Id), CancellationToken.None);

        Assert.False(_match.IsParticipant(Mert));
        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "uow.commit"], _log.Calls);
    }

    [Fact]
    public async Task Leave_TheOrganizer_Is409_HeCancelsInstead()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new LeaveMatchHandler(_matches, _unitOfWork, _clock).HandleAsync(new LeaveMatchCommand(Ahmet, _match.Id), CancellationToken.None));

        Assert.Equal("match.organizer_cannot_withdraw", exception.Code);
    }

    [Fact]
    public async Task Cancel_ByTheOrganizer_CancelsOnce_ASecondTimeIs409()
    {
        var handler = new CancelMatchHandler(_matches, _unitOfWork, _clock);

        await handler.HandleAsync(new CancelMatchCommand(Ahmet, _match.Id), CancellationToken.None);
        var again = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new CancelMatchCommand(Ahmet, _match.Id), CancellationToken.None));

        Assert.Equal(MatchStatus.Cancelled, _match.Status);
        Assert.Equal("match.not_open", again.Code);
    }

    [Fact]
    public async Task Cancel_BySomeoneElse_Is403_AndUnknownMatchIs404()
    {
        var handler = new CancelMatchHandler(_matches, _unitOfWork, _clock);

        var byMert = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new CancelMatchCommand(Mert, _match.Id), CancellationToken.None));
        var unknown = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new CancelMatchCommand(Ahmet, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(("match.not_organizer", "match.not_found"), (byMert.Code, unknown.Code));
        Assert.Equal(MatchStatus.Open, _match.Status);
    }

    [Fact]
    public async Task Capacity_MissingValues_Are400_BeforeAnythingIsLocked()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() =>
            Capacity().HandleAsync(new UpdateMatchCapacityCommand(Ahmet, _match.Id, null, null), CancellationToken.None));

        Assert.Equal(["Capacity", "ExternalPlayerCount"], exception.Errors.Select(e => e.PropertyName).Order());
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task Capacity_ByTheOrganizer_IsUpdated()
    {
        await Capacity().HandleAsync(new UpdateMatchCapacityCommand(Ahmet, _match.Id, 10, 0), CancellationToken.None);

        Assert.Equal((10, 0, 8), (_match.Capacity, _match.ExternalPlayerCount, _match.MissingPlayers));
    }

    [Fact]
    public async Task Capacity_BelowTheRoster_Is409()
    {
        // Kadroda 2 kişi (Ahmet, Mert). 2 kişilik maç onlara yeter; ama 1 kişi de dışarıdan gelecekse 2 < 2 + 1.
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Capacity().HandleAsync(new UpdateMatchCapacityCommand(Ahmet, _match.Id, 2, 1), CancellationToken.None));

        Assert.Equal("match.capacity_exceeded", exception.Code);
        Assert.Equal(14, _match.Capacity);
    }

    private UpdateMatchCapacityHandler Capacity() =>
        new(new UpdateMatchCapacityCommandValidator(), _matches, _unitOfWork, _clock);
}
