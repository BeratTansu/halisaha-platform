using Halisaha.Application.Commands.Stats;
using Halisaha.Application.Queries.Stats;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Stats;

/// <summary>Maç sonucu, istatistiklerim ve sıralama (Dilim 30): kime ne görünür, neyin sayıldığı.</summary>
public sealed class StatsHandlersTests
{
    private static readonly Guid Ahmet = Guid.NewGuid();
    private static readonly Guid Mert = Guid.NewGuid();
    private static readonly Guid Emre = Guid.NewGuid();
    private static readonly DateTimeOffset CompletedAt = new(2026, 12, 20, 20, 0, 0, TimeSpan.Zero);

    private readonly FakeStatsQueries _stats = new();
    private readonly FakeUserQueries _users = new();

    private static MatchStatsPlayerRow Player(
        Guid id, string name, Attendance attendance = Attendance.Present, (int, int)? declared = null, (int, int)? approved = null, Team team = Team.A) =>
        new(id, name, attendance, team, declared?.Item1, declared?.Item2, approved?.Item1, approved?.Item2);

    private static MatchStatsSnapshot Snapshot(params MatchStatsPlayerRow[] players) => new(
        Ahmet, "Ahmet Y.", MatchType.Mixed, MatchStatus.Completed, CompletedAt, true, 5, 3, players,
        [new MatchStatsGuestRow(Guid.NewGuid(), "Eren E.", Team.B, 4, 0), new MatchStatsGuestRow(Guid.NewGuid(), null, Team.B, null, null)]);

    private Task<MatchStatsResult> SeeAsync(Guid actor, TimeSpan after) =>
        new GetMatchStatsHandler(_stats, new FixedTimeProvider(CompletedAt + after)).HandleAsync(new GetMatchStatsQuery(actor, Guid.NewGuid()), default);

    [Fact]
    public async Task Scorers_AreSortedByGoals_WithoutZeros_AbsentPlayers_OrWhatWasWritten()
    {
        _stats.Match = Snapshot(
            Player(Ahmet, "Ahmet Y.", declared: (0, 0)),
            Player(Mert, "Mert K.", declared: (5, 0), approved: (2, 1)),
            Player(Emre, "Emre D.", Attendance.Absent, declared: (9, 0)));

        var result = await SeeAsync(Emre, TimeSpan.FromHours(1));

        Assert.Equal(
            [("Eren E.", new StatLine(4, 0), false), ("Mert K.", new StatLine(2, 1), false)],
            result.Scorers.Select(s => (s.DisplayName, s.Line, s.IsPending)));
        Assert.Null(result.Mine);
        Assert.Null(result.Approvals);
    }

    [Fact]
    public async Task IMayWrite_UntilItIsApproved_OrSevenDaysPass()
    {
        _stats.Match = Snapshot(Player(Ahmet, "Ahmet Y."), Player(Mert, "Mert K.", declared: (1, 0)), Player(Emre, "Emre D.", declared: (1, 0), approved: (1, 0)));

        Assert.Equal(CompletedAt.AddDays(7), (await SeeAsync(Mert, TimeSpan.FromDays(7))).DeclarableUntil);
        Assert.Null((await SeeAsync(Mert, TimeSpan.FromDays(7) + TimeSpan.FromTicks(1))).DeclarableUntil);
        Assert.Null((await SeeAsync(Emre, TimeSpan.FromHours(1))).DeclarableUntil);
    }

    [Fact]
    public async Task OnlyTheOrganizer_GetsTheApprovalList_OpenForFourteenDays()
    {
        _stats.Match = Snapshot(Player(Ahmet, "Ahmet Y.", declared: (1, 0)), Player(Mert, "Mert K."), Player(Emre, "Emre D.", Attendance.NotRecorded));

        var sheet = (await SeeAsync(Ahmet, TimeSpan.FromDays(14))).Approvals!;

        Assert.True(sheet.IsOpen);
        Assert.Equal([Ahmet, Mert], sheet.Players.Select(p => p.PlayerId)); // kendi beyanı da listede, "geldi" olmayan yok
        Assert.Equal(2, sheet.Guests.Count);
        Assert.False((await SeeAsync(Ahmet, TimeSpan.FromDays(14) + TimeSpan.FromTicks(1))).Approvals!.IsOpen);
        Assert.Null((await SeeAsync(Mert, TimeSpan.FromHours(1))).Approvals);
    }

    [Fact]
    public async Task MyHistory_ShowsTheScoreFromMySide_AndWhatIsStillWaiting()
    {
        _stats.Played.Add(new PlayedMatchRow(Guid.NewGuid(), CompletedAt, "Saha", MatchType.Mixed, Team.B, 5, 3, 2, 0, null, null, false));
        _stats.Played.Add(new PlayedMatchRow(Guid.NewGuid(), CompletedAt, "Saha", MatchType.Mixed, Team.A, null, null, 3, 0, 1, 1, true));

        var result = await new GetMyStatsHandler(_stats, _users).HandleAsync(new GetMyStatsQuery(Mert, null), default);

        Assert.Equal((3, 5, MatchOutcome.Lost, new StatLine(2, 0), true),
            (result.Matches[0].OurScore, result.Matches[0].TheirScore, result.Matches[0].Outcome, result.Matches[0].Line, result.Matches[0].IsPending));
        Assert.Equal(((int?)null, (MatchOutcome?)null, new StatLine(1, 1), false),
            (result.Matches[1].OurScore, result.Matches[1].Outcome, result.Matches[1].Line, result.Matches[1].IsPending));
    }

    [Fact]
    public async Task TheHistory_ComesTenAtATime()
    {
        _stats.Played.AddRange(Enumerable.Range(0, 11).Select(_ =>
            new PlayedMatchRow(Guid.NewGuid(), CompletedAt, "Saha", MatchType.Mixed, Team.A, null, null, null, null, null, null, false)));
        var handler = new GetMyStatsHandler(_stats, _users);

        var first = await handler.HandleAsync(new GetMyStatsQuery(Mert, 1), default);
        var second = await handler.HandleAsync(new GetMyStatsQuery(Mert, 2), default);

        Assert.Equal((10, true, 1, false), (first.Matches.Count, first.HasMore, second.Matches.Count, second.HasMore));
        Assert.Equal("stats.invalid_page",
            (await Assert.ThrowsAsync<DomainException>(() => handler.HandleAsync(new GetMyStatsQuery(Mert, 0), default))).Code);
    }

    [Fact]
    public async Task WithoutAProfile_ThereAreNoStatsAndNoRanking()
    {
        _users.HasPlayerProfile = false;

        Assert.Equal("profile.required", (await Assert.ThrowsAsync<DomainException>(
            () => new GetMyStatsHandler(_stats, _users).HandleAsync(new GetMyStatsQuery(Mert, null), default))).Code);
        Assert.Equal("profile.required", (await Assert.ThrowsAsync<DomainException>(
            () => new RankFriendsHandler(_stats, _users).HandleAsync(new RankFriendsQuery(Mert, null), default))).Code);
    }

    [Fact]
    public async Task Ranking_EqualGoals_LooksAtAssists_AndTrueTiesShareARank()
    {
        _stats.Ranked.AddRange(
        [
            new RankedPlayerRow(Ahmet, "Ahmet Y.", 5, 3, 0),
            new RankedPlayerRow(Mert, "Mert K.", 9, 3, 2),
            new RankedPlayerRow(Emre, "Emre D.", 4, 3, 0),
        ]);

        var ranking = await new RankFriendsHandler(_stats, _users).HandleAsync(new RankFriendsQuery(Ahmet, null), default);

        Assert.Equal([(1, "Mert K.", false), (2, "Emre D.", false), (2, "Ahmet Y.", true)], ranking.Select(r => (r.Rank, r.DisplayName, r.IsMe)));
    }

    [Fact]
    public async Task AnEmptyApproval_IsRefusedBeforeTheDatabase()
    {
        var handler = new ApproveStatsHandler(null!, null!, TimeProvider.System);

        Assert.Equal("stats.nothing_to_approve", (await Assert.ThrowsAsync<DomainException>(
            () => handler.HandleAsync(new ApproveStatsCommand(Ahmet, Guid.NewGuid(), [], []), default))).Code);
    }
}
