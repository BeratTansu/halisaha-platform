using FluentValidation;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>"Böyle mi oynadınız?" (Dilim 22): gövdesiz onay, düzeltme, ve bozuk düzeltmenin kilide gitmeden reddi.</summary>
public class ConfirmPlayedLineupHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 3, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CompletedAt = StartsAt.AddHours(2);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.WithOpponent, StartsAt, 5, 0, null, StartsAt.AddDays(-1));

    public ConfirmPlayedLineupHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _match.Complete(Ahmet, CompletedAt);
    }

    [Fact]
    public async Task WithoutACorrection_ConfirmsInsideTheLock()
    {
        await Handler().HandleAsync(new ConfirmPlayedLineupCommand(Ahmet, _match.Id, null), CancellationToken.None);

        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "uow.commit"], _log.Calls);
        Assert.Equal(PlayedLineupSource.OrganizerConfirmed, _match.PlayedLineupSource);
    }

    [Fact]
    public async Task WithACorrection_RecordsTheNewPlace()
    {
        var correction = new ArrangeLineupCommand(Ahmet, _match.Id, "2-1-1", null,
            [new LineupPlacementEntry(Ahmet, Team.A, Position.Forward, 0)]);

        await Handler().HandleAsync(new ConfirmPlayedLineupCommand(Ahmet, _match.Id, correction), CancellationToken.None);

        var ahmet = _match.ParticipationOf(Ahmet)!;
        Assert.Equal((Team.A, Position.Forward, 0), (ahmet.PlayedTeam!.Value, ahmet.PlayedLine!.Value, ahmet.PlayedOrder!.Value));
        Assert.Equal(new Formation(2, 1, 1), _match.PlayedFormationA);
    }

    [Fact]
    public async Task ABrokenCorrection_IsRejectedBeforeTheLock()
    {
        var correction = new ArrangeLineupCommand(Ahmet, _match.Id, "2-1-1", null, [new LineupPlacementEntry(Ahmet, null, Position.Forward, 0)]);
        var unparsable = new ArrangeLineupCommand(Ahmet, _match.Id, "iki", null, [new LineupPlacementEntry(Ahmet, Team.A, Position.Forward, 0)]);

        await Assert.ThrowsAsync<ValidationException>(() =>
            Handler().HandleAsync(new ConfirmPlayedLineupCommand(Ahmet, _match.Id, correction), CancellationToken.None));
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            Handler().HandleAsync(new ConfirmPlayedLineupCommand(Ahmet, _match.Id, unparsable), CancellationToken.None));

        Assert.Equal("lineup.invalid_formation", ex.Code);
        Assert.Empty(_log.Calls);
        Assert.Equal(PlayedLineupSource.Plan, _match.PlayedLineupSource);
    }

    private ConfirmPlayedLineupHandler Handler() =>
        new(new ArrangeLineupCommandValidator(), _matches, _unitOfWork, new FixedTimeProvider(CompletedAt.AddHours(1)));
}
