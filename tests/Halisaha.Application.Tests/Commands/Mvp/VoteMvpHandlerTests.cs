using FluentValidation;
using Halisaha.Application.Commands.Mvp;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.Extensions.Logging.Abstractions;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Mvp;

/// <summary>
/// MVP oyu (Dilim 22): kilit → oylar → kural → ekle → herkes oy verdiyse aynı transaction'da açıkla. Açıklama işi 48 saati dolan
/// maçları açıklar. Ahmet organizatör; Mert, Emre, Can \"geldi\".
/// </summary>
public class VoteMvpHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 3, 17, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CompletedAt = StartsAt.AddHours(2);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");
    private static readonly Guid Emre = Guid.Parse("b0000000-0000-4000-8000-000000000003");
    private static readonly Guid Can = Guid.Parse("b0000000-0000-4000-8000-000000000004");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMvpVoteRepository _votes;
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, StartsAt, 14, 0, null, StartsAt.AddDays(-1));

    public VoteMvpHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _votes = new FakeMvpVoteRepository(_log, _unitOfWork);
        foreach (var player in new[] { Mert, Emre, Can })
        {
            RequestPolicy.Accept(_match, RequestPolicy.Apply(_match, player, [], StartsAt.AddHours(-5)), Ahmet, StartsAt.AddHours(-4));
            _match.TakeNotifications();
        }

        _match.Complete(Ahmet, CompletedAt);
        foreach (var player in new[] { Mert, Emre, Can })
        {
            _match.RecordAttendance(Ahmet, player, Attendance.Present, CompletedAt);
        }
    }

    [Fact]
    public async Task Vote_InsideTheLock_AndTheResultWaitsWhileSomeoneHasNotVoted()
    {
        await Vote(Mert, Emre);

        Assert.Equal(["uow.begin", "matches.lock (in transaction)", "mvp.votes (in transaction)", "mvp.add (in transaction)", "uow.commit"], _log.Calls);
        var vote = Assert.Single(_votes.Stored);
        Assert.Equal((Mert, (Guid?)Emre), (vote.VoterId, vote.CandidatePlayerId));
        Assert.Null(_match.MvpRevealedAt);
    }

    [Fact]
    public async Task TheLastVote_RevealsTheResult_InTheSameTransaction_AndTellsTheWinner()
    {
        await Vote(Mert, Emre);
        await Vote(Emre, Mert);
        await Vote(Can, Emre);
        Assert.Null(_match.MvpRevealedAt);

        await Vote(Ahmet, Emre);

        Assert.Equal(CompletedAt.AddHours(1), _match.MvpRevealedAt);
        Assert.Equal(Emre, Assert.Single(_match.Mvps).PlayerId);
        var told = Assert.Single(_match.TakeNotifications(), n => n.Type == NotificationType.MvpAwarded);
        Assert.Equal((NotificationType.MvpAwarded, Emre, (Guid?)null), (told.Type, told.RecipientUserId, told.ActorUserId));
    }

    [Fact]
    public async Task ABrokenBody_Is400_BeforeTheLock_AndASecondVoteIs409()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handler(CompletedAt.AddHours(1))
            .HandleAsync(new VoteMvpCommand(Mert, _match.Id, Emre, Guid.NewGuid()), CancellationToken.None));
        Assert.Empty(_log.Calls);

        await Vote(Mert, Emre);
        var again = await Assert.ThrowsAsync<DomainException>(() => Vote(Mert, Can));
        Assert.Equal("mvp.already_voted", again.Code);
    }

    [Fact]
    public async Task TheRevealJob_AnnouncesMatchesPastTheWindow_AndAsksForTheRightCutoff()
    {
        await Vote(Mert, Emre);
        await Vote(Emre, Mert);
        await Vote(Can, Emre);
        _votes.Due.Add(_match.Id);
        var now = CompletedAt + MatchRules.MvpVotingWindow + TimeSpan.FromMinutes(5);

        var revealed = await new RevealDueMvpsHandler(_matches, _votes, _unitOfWork, new FixedTimeProvider(now), NullLogger<RevealDueMvpsHandler>.Instance)
            .HandleAsync(CancellationToken.None);

        Assert.Equal(1, revealed);
        Assert.Equal(now - MatchRules.MvpVotingWindow, _votes.ReceivedCutoff);
        Assert.Equal((now, Emre), (_match.MvpRevealedAt!.Value, Assert.Single(_match.Mvps).PlayerId!.Value));
    }

    [Fact]
    public async Task TheRevealJob_KeepsGoing_WhenOneMatchFails()
    {
        _votes.Due.Add(Guid.NewGuid()); // yok: 404 — loglanır, sıradaki denenir
        _votes.Due.Add(_match.Id);
        await Vote(Mert, Emre);
        var now = CompletedAt + MatchRules.MvpVotingWindow + TimeSpan.FromMinutes(5);

        var revealed = await new RevealDueMvpsHandler(_matches, _votes, _unitOfWork, new FixedTimeProvider(now), NullLogger<RevealDueMvpsHandler>.Instance)
            .HandleAsync(CancellationToken.None);

        Assert.Equal(1, revealed);
        Assert.Empty(_match.Mvps); // tek oy: MVP yok, ama sonuç açıklandı
        Assert.Equal(now, _match.MvpRevealedAt);
    }

    private Task Vote(Guid voter, Guid candidate) =>
        Handler(CompletedAt.AddHours(1)).HandleAsync(new VoteMvpCommand(voter, _match.Id, candidate, null), CancellationToken.None);

    private VoteMvpHandler Handler(DateTimeOffset now) =>
        new(new VoteMvpCommandValidator(), _matches, _votes, _unitOfWork, new FixedTimeProvider(now));
}
