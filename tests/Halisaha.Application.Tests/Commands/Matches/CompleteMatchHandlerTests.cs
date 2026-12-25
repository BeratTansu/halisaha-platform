using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Matches;

/// <summary>Tamamlama (Dilim 9): kilit → domain → commit; saati handler TimeProvider'dan alır, istemciden değil.</summary>
public class CompleteMatchHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 3, 17, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchQueries _queries;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, StartsAt, 14, 2, null, StartsAt.AddDays(-1));

    public CompleteMatchHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _queries = new FakeMatchQueries { Log = _log };
        _queries.PreferredPositions[Ahmet] = Position.Goalkeeper;
        _queries.PreferredPositions[Mert] = Position.Forward;
        var request = RequestPolicy.Apply(_match, Mert, [], StartsAt.AddHours(-5));
        RequestPolicy.Accept(_match, request, Ahmet, StartsAt.AddHours(-4)); // Mert kadroda
    }

    [Fact]
    public async Task Complete_AfterKickOff_CompletesInsideTheLockedTransaction_AndTheOrganizerIsPresent()
    {
        var now = StartsAt.AddHours(2);

        await Handler(now).HandleAsync(new CompleteMatchCommand(Ahmet, _match.Id), CancellationToken.None);

        // Dilim 22: pozisyonlar kilitten sonra okunur (kilit transaction'daki ilk okuma).
        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "queries.positions", "uow.commit"], _log.Calls);
        Assert.Equal((MatchStatus.Completed, now), (_match.Status, _match.CompletedAt));
        Assert.Equal(Attendance.Present, _match.ParticipationOf(Ahmet)!.Attendance);
        Assert.Equal(Attendance.NotRecorded, _match.ParticipationOf(Mert)!.Attendance); // Mert'i yoklama işaretler, tamamlama değil
    }

    [Fact]
    public async Task Complete_ByAPlayer_Is403_AndUnknownMatchIs404()
    {
        var handler = Handler(StartsAt.AddHours(2));

        var byMert = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new CompleteMatchCommand(Mert, _match.Id), CancellationToken.None));
        var unknown = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new CompleteMatchCommand(Ahmet, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(("match.not_organizer", "match.not_found"), (byMert.Code, unknown.Code));
        Assert.Equal(MatchStatus.Open, _match.Status);
        Assert.DoesNotContain("uow.commit", _log.Calls);
    }

    [Theory]
    [InlineData(-1, "match.not_started")] // bir dakika erken
    [InlineData(7 * 24 * 60 + 1, "match.completion_window_closed")] // 7 gün + 1 dakika
    public async Task Complete_OutsideItsWindow_Is409(int minutesAfterStart, string code)
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            Handler(StartsAt.AddMinutes(minutesAfterStart)).HandleAsync(new CompleteMatchCommand(Ahmet, _match.Id), CancellationToken.None));

        Assert.Equal(code, exception.Code);
        Assert.Equal(MatchStatus.Open, _match.Status);
    }

    [Fact]
    public async Task Complete_Twice_IsAnEventThatHappensOnce_TheSecondIs409()
    {
        var handler = Handler(StartsAt.AddHours(2));
        await handler.HandleAsync(new CompleteMatchCommand(Ahmet, _match.Id), CancellationToken.None);

        var again = await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new CompleteMatchCommand(Ahmet, _match.Id), CancellationToken.None));

        Assert.Equal("match.not_open", again.Code);
    }

    // Dilim 22 (N22-1 A): tamamlanınca o anki saha oynanan kadro olarak kaydedilir; kural okunan pozisyonları kullanır.
    [Fact]
    public async Task Complete_RecordsThePlayedLineupFromThePreferredPositions()
    {
        await Handler(StartsAt.AddHours(2)).HandleAsync(new CompleteMatchCommand(Ahmet, _match.Id), CancellationToken.None);

        Assert.Equal(PlayedLineupSource.Plan, _match.PlayedLineupSource);
        Assert.Equal(Position.Goalkeeper, _match.ParticipationOf(Ahmet)!.PlayedLine);
        Assert.Equal(Position.Forward, _match.ParticipationOf(Mert)!.PlayedLine);
    }

    private CompleteMatchHandler Handler(DateTimeOffset now) => new(_matches, _queries, new FakeSquadRepository(), _unitOfWork, new FixedTimeProvider(now));
}
