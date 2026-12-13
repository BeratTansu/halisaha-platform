using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>Dilim 25: organizatörün taslağının denge puanı (karar 25-2 A). Yazmaz; önizlemeyle aynı girdi ve aynı ölçütler.</summary>
public sealed class ScoreTeamBalanceHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("e0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("e0000000-0000-4000-8000-000000000002");
    private static readonly Guid Emre = Guid.Parse("e0000000-0000-4000-8000-000000000003");
    private static readonly Guid Deniz = Guid.Parse("e0000000-0000-4000-8000-000000000004");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchQueries _queries = new();
    private readonly FakePlayerStatsQueries _stats = new();
    private readonly FakeBalanceProfileQueries _profiles = new();

    public ScoreTeamBalanceHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork);
    }

    [Fact]
    public async Task TheProposal_ScoresWhatThePreviewSaid()
    {
        // "Uygula"dan önce taslak = öneri: aynı puan. Elle bir değişiklik yapılınca puan buradan gelir.
        var match = Arrange();
        Stats(Ahmet, 5);
        Stats(Mert, 1);
        Stats(Emre, 4);
        Stats(Deniz, 2);
        var preview = await new PreviewTeamBalanceHandler(new PreviewTeamBalanceQueryValidator(), Inputs())
            .HandleAsync(new PreviewTeamBalanceQuery(Ahmet, match.Id), CancellationToken.None);

        var score = await Handler().HandleAsync(new ScoreTeamBalanceQuery(Ahmet, match.Id, DraftOf(match.Id, preview.Roster)), CancellationToken.None);

        Assert.Equal(preview.Balance.Cost, score.Cost, precision: 12);
        Assert.Equal(preview.Balance.Criteria, score.Criteria);
        Assert.Equal(["matches.read (OUTSIDE transaction)", "matches.read (OUTSIDE transaction)"], _log.Calls); // yazma yok
    }

    [Fact]
    public async Task Strength_FollowsTheDraft()
    {
        var match = Arrange();
        Stats(Ahmet, 5);
        Stats(Mert, 5);
        Stats(Emre, 1);
        Stats(Deniz, 1);

        var together = await Score(match.Id, (Ahmet, Team.A, Position.Goalkeeper), (Mert, Team.A, Position.Defender), (Emre, Team.B, Position.Goalkeeper), (Deniz, Team.B, Position.Defender));
        var split = await Score(match.Id, (Ahmet, Team.A, Position.Goalkeeper), (Emre, Team.A, Position.Defender), (Mert, Team.B, Position.Goalkeeper), (Deniz, Team.B, Position.Defender));

        Assert.Equal(0, Criterion(together, BalanceCriterion.Strength)); // 10 − 2 = 8, oyuncu başına 4 > 1
        Assert.Equal(100, Criterion(split, BalanceCriterion.Strength));
    }

    [Fact]
    public async Task PlayersWhoJustPlayedTogether_CostVariety()
    {
        // Ahmet ile Mert son iki maçta aynı takımdaydı; Emre ile Deniz hiç oynamamış.
        var match = Arrange();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        Recent(Ahmet, (first, Team.A), (second, Team.B));
        Recent(Mert, (first, Team.A), (second, Team.B));

        var together = await Score(match.Id, (Ahmet, Team.A, Position.Goalkeeper), (Mert, Team.A, Position.Defender), (Emre, Team.B, Position.Goalkeeper), (Deniz, Team.B, Position.Defender));
        var apart = await Score(match.Id, (Ahmet, Team.A, Position.Goalkeeper), (Emre, Team.A, Position.Defender), (Mert, Team.B, Position.Goalkeeper), (Deniz, Team.B, Position.Defender));

        Assert.Equal(0, Criterion(together, BalanceCriterion.Variety));
        Assert.Equal(100, Criterion(apart, BalanceCriterion.Variety));
    }

    [Fact]
    public async Task AFamiliarSpot_FitsBetter_OnTheTeamsOwnSide()
    {
        // Emre'nin profili forvet; son maçında B'de defansın ekranda solundaki yerde oynadı: B için bu "sağ bek". A'da sağ bek
        // ekranın sağındaki yer. Aynı yere koyunca (taraf takımın kendisine göre) pozisyon uyumu artar.
        var match = Arrange(capacity: 12); // 6'ya 6: 2-2-1
        _profiles.Profiles[Emre] = Profile(Position.Forward, [new PlayedSlotRecord(Guid.NewGuid(), Team.B, Position.Defender, 0, new Formation(2, 2, 1))]);

        var familiar = await Score(match.Id, ("2-2-1", "2-2-1"), (Emre, Team.A, Position.Defender, 1));
        var other = await Score(match.Id, ("2-2-1", "2-2-1"), (Emre, Team.A, Position.Defender, 0));

        Assert.True(Criterion(familiar, BalanceCriterion.PositionFit) > Criterion(other, BalanceCriterion.PositionFit));
    }

    [Fact]
    public async Task SomeoneNotInTheMatch_Is409RosterChanged()
    {
        var match = Arrange();

        var error = await Assert.ThrowsAsync<DomainException>(() => Score(match.Id, (Guid.NewGuid(), Team.A, Position.Goalkeeper)));

        Assert.Equal(("lineup.roster_changed", DomainErrorKind.Conflict), (error.Code, error.Kind));
    }

    [Fact]
    public async Task TheLineupRules_AreThePutRules()
    {
        var match = Arrange();

        var taken = await Assert.ThrowsAsync<DomainException>(() =>
            Score(match.Id, (Ahmet, Team.A, Position.Goalkeeper), (Mert, Team.A, Position.Goalkeeper)));
        var formation = await Assert.ThrowsAsync<DomainException>(() =>
            Handler().HandleAsync(new ScoreTeamBalanceQuery(Ahmet, match.Id, new ArrangeLineupCommand(Ahmet, match.Id, "x", "1-0-0", [])), CancellationToken.None));
        var wrongSize = await Assert.ThrowsAsync<DomainException>(() => Score(match.Id, ("2-2-1", "1-0-0")));

        Assert.Equal("lineup.slot_taken", taken.Code);
        Assert.Equal("lineup.invalid_formation", formation.Code);
        Assert.Equal("lineup.invalid_formation", wrongSize.Code);
    }

    [Fact]
    public async Task TheShape_IsCheckedFirst()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handler().HandleAsync(
            new ScoreTeamBalanceQuery(Ahmet, Guid.NewGuid(), new ArrangeLineupCommand(Ahmet, Guid.NewGuid(), "1-0-0", "1-0-0", null)), CancellationToken.None));
        await Assert.ThrowsAsync<ValidationException>(() => Handler().HandleAsync(
            new ScoreTeamBalanceQuery(Ahmet, Guid.NewGuid(), new ArrangeLineupCommand(Ahmet, Guid.NewGuid(), "1-0-0", "1-0-0", []), [new GuestLevelEntry(Guid.NewGuid(), 9)]),
            CancellationToken.None));
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task OnlyTheOrganizer()
    {
        var match = Arrange();

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Handler().HandleAsync(new ScoreTeamBalanceQuery(Mert, match.Id, new ArrangeLineupCommand(Mert, match.Id, "1-0-0", "1-0-0", [])), CancellationToken.None));

        Assert.Equal("match.not_organizer", error.Code);
        Assert.Equal(0, _profiles.Calls);
    }

    private Task<BalanceScore> Score(Guid matchId, params (Guid Id, Team Team, Position Line)[] placements) =>
        Score(matchId, ("1-0-0", "1-0-0"), [.. placements.Select(p => (p.Id, p.Team, p.Line, 0))]);

    private Task<BalanceScore> Score(Guid matchId, (string A, string B) formations, params (Guid Id, Team Team, Position Line, int Order)[] placements) =>
        Handler().HandleAsync(
            new ScoreTeamBalanceQuery(Ahmet, matchId, new ArrangeLineupCommand(
                Ahmet, matchId, formations.A, formations.B,
                [.. placements.Select(p => new LineupPlacementEntry(p.Id, p.Team, p.Line, p.Order))])),
            CancellationToken.None);

    private static ArrangeLineupCommand DraftOf(Guid matchId, MatchRosterResult roster)
    {
        var placements = roster.Lineup!.Teams
            .SelectMany(t => t.Slots.Select((slot, k) => (t, slot, Order: t.Slots.Take(k).Count(s => s.Line == slot.Line))))
            .Where(x => x.slot.PlayerIndex is not null)
            .Select(x => (LineupPlacementEntry?)new LineupPlacementEntry(roster.Players[x.slot.PlayerIndex!.Value].PlayerId!.Value, x.t.Team, x.slot.Line, x.Order))
            .ToList();
        var a = roster.Lineup.Teams.Single(t => t.Team == Team.A).Formation.ToString();
        var b = roster.Lineup.Teams.Single(t => t.Team == Team.B).Formation.ToString();
        return new ArrangeLineupCommand(Ahmet, matchId, a, b, placements);
    }

    private static int Criterion(BalanceScore score, BalanceCriterion criterion) => score.Criteria.Single(c => c.Criterion == criterion).Score;

    private Match Arrange(int capacity = 4)
    {
        Guid[] members = [Ahmet, Mert, Emre, Deniz];
        var match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), capacity, [], null, Now.AddDays(-1));
        foreach (var member in members.Where(m => m != Ahmet))
        {
            var request = RequestPolicy.Apply(match, member, [], Now.AddHours(-2));
            RequestPolicy.Accept(match, request, Ahmet, Now.AddHours(-1));
        }

        _matches.Stored = match;
        _queries.Roster = new MatchRosterResult(
            [.. members.Select((m, i) => new RosterPlayerResult($"Oyuncu {i}", Position.Forward, m == Ahmet, m == Ahmet, null, null, null, null, m))],
            0, MatchType.Mixed, capacity, Guests: []);
        return match;
    }

    private void Stats(Guid id, int level) => _stats.Snapshots[id] = new PlayerStatsSnapshot(0, null, [], level);

    private static BalanceProfileSnapshot Profile(Position primary, IReadOnlyList<PlayedSlotRecord>? recent = null) =>
        new(primary, null, PlayingSide.Any, PlayerAssessment.Provisional(3, primary, null), [], recent ?? []);

    private void Recent(Guid id, params (Guid Match, Team Team)[] matches) =>
        _profiles.Profiles[id] = Profile(Position.Forward, [.. matches.Select(m => new PlayedSlotRecord(m.Match, m.Team, Position.Forward, 0, new Formation(1, 0, 0)))]);

    private TeamBalanceInputs Inputs() => new(_matches, _queries, _stats, _profiles, new FixedTimeProvider(Now));

    private ScoreTeamBalanceHandler Handler() => new(new ArrangeLineupCommandValidator(), new PreviewTeamBalanceQueryValidator(), Inputs());
}
