using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 25 (karar 31): dengenin beş ölçütü ve puanı.</summary>
public sealed class BalanceCriteriaTests
{
    // 4'e 4'te tek diziliş 1-1-1: yerler kale, defans, orta saha, forvet.
    private static readonly Formation OneOneOne = new(1, 1, 1);

    internal static BalancePlayer P(
        Position? primary = Position.Midfielder,
        double strength = 3,
        BalanceAttributes? attributes = null,
        Position? secondary = null,
        PlayingSide side = PlayingSide.Any,
        PlayedSpot[]? recent = null,
        Team? fixedTeam = null,
        Team? current = null,
        bool guest = false) =>
        new(Guid.NewGuid(), guest, primary, secondary, side, strength, attributes ?? BalanceAttributes.Uniform(strength), recent ?? [], current, fixedTeam);

    private static BalanceProblem Problem(int teamSize, IReadOnlyList<BalancePlayer> players, params RecentTeammates[] teammates) =>
        new(teamSize, players, teammates);

    private static BalanceArrangement Arrange(Formation a, Formation b, params BalancePlayer?[] slots) =>
        new(a, b, slots.Select(p => p?.Id).ToArray());

    private static double CostOf(BalanceScore score, BalanceCriterion criterion) =>
        score.Criteria.Single(c => c.Criterion == criterion).Cost;

    [Theory]
    [InlineData(Position.Defender, null, Position.Defender, 0.0)]           // kendi hattı
    [InlineData(Position.Defender, Position.Forward, Position.Forward, 0.4)] // ikinci pozisyonu
    [InlineData(null, null, Position.Forward, 0.3)]                          // pozisyonu bilinmeyen +1
    [InlineData(Position.Defender, null, Position.Midfielder, 0.7)]          // komşu hat
    [InlineData(Position.Defender, null, Position.Forward, 1.0)]             // uzak hat
    [InlineData(Position.Goalkeeper, null, Position.Defender, 1.0)]          // sahada kaleci
    [InlineData(Position.Defender, null, Position.Goalkeeper, 1.0)]          // kalede kaleci olmayan
    [InlineData(null, null, Position.Goalkeeper, 1.0)]                       // kalede bilinmeyen
    [InlineData(Position.Forward, Position.Goalkeeper, Position.Goalkeeper, 0.4)]
    [InlineData(Position.Goalkeeper, null, Position.Goalkeeper, 0.0)]
    public void FitCost_ByLine(Position? primary, Position? secondary, Position line, double expected) =>
        Assert.Equal(expected, BalanceCriteria.FitCost(P(primary, secondary: secondary), line, PlayingSide.Center), precision: 9);

    [Theory]
    [InlineData(PlayingSide.Left, PlayingSide.Right, 0.2)]  // yanlış kanat
    [InlineData(PlayingSide.Left, PlayingSide.Left, 0.0)]
    [InlineData(PlayingSide.Left, PlayingSide.Center, 0.0)] // ortada taraf yok
    [InlineData(PlayingSide.Center, PlayingSide.Right, 0.2)]
    [InlineData(PlayingSide.Any, PlayingSide.Right, 0.0)]
    public void FitCost_AddsTheWrongSide(PlayingSide preferred, PlayingSide slot, double expected) =>
        Assert.Equal(expected, BalanceCriteria.FitCost(P(Position.Defender, side: preferred), Position.Defender, slot), precision: 9);

    [Fact]
    public void FitCost_FamiliarSpotIsCheaper_ButNeverBelowZero()
    {
        var adjacent = P(Position.Defender, recent: [new PlayedSpot(Position.Midfielder, PlayingSide.Left)]);
        Assert.Equal(0.55, BalanceCriteria.FitCost(adjacent, Position.Midfielder, PlayingSide.Left), precision: 9);
        Assert.Equal(0.7, BalanceCriteria.FitCost(adjacent, Position.Midfielder, PlayingSide.Right), precision: 9); // başka taraf

        var own = P(Position.Defender, recent: [new PlayedSpot(Position.Defender, PlayingSide.Center)]);
        Assert.Equal(0.0, BalanceCriteria.FitCost(own, Position.Defender, PlayingSide.Center), precision: 9);
    }

    [Fact]
    public void APerfectArrangement_Scores100()
    {
        BalancePlayer[] a = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(100, score.Total);
        Assert.Equal(
            [BalanceCriterion.Strength, BalanceCriterion.PositionFit, BalanceCriterion.LineMatchup, BalanceCriterion.AttributeBalance, BalanceCriterion.Variety],
            score.Criteria.Select(c => c.Criterion));
        Assert.Equal([5, 4, 3, 2, 1], score.Criteria.Select(c => c.Weight));
        Assert.All(score.Criteria, c => Assert.Equal(100, c.Score));
    }

    [Fact]
    public void Strength_IsTheGapPerPlayer_CappedAtOne()
    {
        // 4'e 4: A 3+3+3+3 = 12, B 3+3+3+1 = 10 → 2 / 4 = 0,5. Kaleciler de sayılır.
        BalancePlayer[] a = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper, strength: 1, attributes: BalanceAttributes.Uniform(3)), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(0.5, CostOf(score, BalanceCriterion.Strength), precision: 9);
        Assert.Equal(83, score.Total); // 100 · (1 − 5 · 0,5 / 15)
        Assert.Equal(50, score.Criteria[0].Score);
    }

    [Fact]
    public void LineMatchup_ComparesEachAttackWithTheOtherDefence()
    {
        // A: forvet (hız+şut)/2 = 4, defans (defans+hız)/2 = 3. B: forvet 3, defans 3.
        // A'nın üstünlüğü 4 − 3 = 1, B'ninki 3 − 3 = 0 → |1 − 0| / 2 = 0,5.
        var strongForward = P(Position.Forward, attributes: new BalanceAttributes(4, 4, 3, 3, 3));
        BalancePlayer[] a = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), strongForward];
        BalancePlayer[] b = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(0.5, CostOf(score, BalanceCriterion.LineMatchup), precision: 9);
    }

    [Fact]
    public void LineMatchup_DefenceIsDefendingAndPace()
    {
        // A'nın defansı (defans 5 + hız 3) / 2 = 4. B'nin forveti 3 → B'nin üstünlüğü 3 − 4 = −1, A'nınki 0.
        var stopper = P(Position.Defender, attributes: new BalanceAttributes(3, 3, 3, 3, 5));
        BalancePlayer[] a = [P(Position.Goalkeeper), stopper, P(Position.Midfielder), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(0.5, CostOf(score, BalanceCriterion.LineMatchup), precision: 9);
    }

    [Fact]
    public void LineMatchup_TwoStrongAttacksAgainstTwoStrongDefences_AreEven()
    {
        // İki takımın da forveti güçlü, defansı da güçlü: üstünlükler eşit, maliyet yok (güç farkı yok sayılmaz, ayrı ölçüt).
        var forward = new BalanceAttributes(5, 5, 3, 3, 3);
        var defender = new BalanceAttributes(5, 3, 3, 3, 5);
        BalancePlayer[] a = [P(Position.Goalkeeper), P(Position.Defender, attributes: defender), P(Position.Midfielder), P(Position.Forward, attributes: forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper), P(Position.Defender, attributes: defender), P(Position.Midfielder), P(Position.Forward, attributes: forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(0, CostOf(score, BalanceCriterion.LineMatchup), precision: 9);
    }

    [Fact]
    public void AttributeBalance_IsTheMeanGapOfFieldPlayers_KeepersLeftOut()
    {
        // Saha oyuncularında yalnızca hız farkı: A ortalaması (5+3+3)/3, B 3 → 2/3; beş özelliğin ortalaması 2/15.
        // Kalecilerin özellikleri çok farklı ama sayılmaz.
        BalancePlayer[] a = [P(Position.Goalkeeper, attributes: BalanceAttributes.Uniform(1)), P(Position.Defender), P(Position.Midfielder, attributes: new BalanceAttributes(5, 3, 3, 3, 3)), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper, attributes: BalanceAttributes.Uniform(5)), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(2.0 / 15, CostOf(score, BalanceCriterion.AttributeBalance), precision: 9);
    }

    [Fact]
    public void Variety_IsTheShareOfRecentPairsThatStayTogether()
    {
        BalancePlayer[] a = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];
        var problem = Problem(4, [.. a, .. b],
            new RecentTeammates(a[1].Id, a[2].Id, 3),  // yine birlikte
            new RecentTeammates(a[3].Id, b[3].Id, 1)); // ayrıldı

        var score = BalanceCriteria.Evaluate(problem, Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(0.75, CostOf(score, BalanceCriterion.Variety), precision: 9);
    }

    [Fact]
    public void Variety_WithoutHistory_CostsNothing()
    {
        BalancePlayer[] a = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Goalkeeper), P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [.. a, .. b]));

        Assert.Equal(0, CostOf(score, BalanceCriterion.Variety));
    }

    [Fact]
    public void PositionFit_IsAveragedOverPlacedPlayers_AnEmptyGoalCostsNothing()
    {
        // Kaleci yok: iki takımda kale boş (Dilim 15: "kaleci lazım"). Bir forvet defansta: 1 / 6.
        BalancePlayer[] a = [P(Position.Forward), P(Position.Midfielder), P(Position.Forward)];
        BalancePlayer[] b = [P(Position.Defender), P(Position.Midfielder), P(Position.Forward)];

        var score = BalanceCriteria.Evaluate(Problem(4, [.. a, .. b]), Arrange(OneOneOne, OneOneOne, [null, .. a, null, .. b]));

        Assert.Equal(1.0 / 6, CostOf(score, BalanceCriterion.PositionFit), precision: 9);
    }

    [Fact]
    public void Sides_AreTheTeamsOwn_SoTeamBIsMirrored()
    {
        // 2-1-1'de defansın ilk yeri: A için sol, B için sağ (B ekranın üstünde, aşağı oynar).
        var twoOneOne = new Formation(2, 1, 1);
        var leftBack = P(Position.Defender, side: PlayingSide.Left);
        var others = Enumerable.Range(0, 9).Select(_ => P(Position.Midfielder)).ToArray();
        var players = new[] { leftBack }.Concat(others).ToArray();

        double FitWhenFirstDefenderOf(Team team)
        {
            var slots = new BalancePlayer?[10];
            var offset = team == Team.A ? 0 : 5;
            slots[offset + 1] = leftBack;
            var rest = new Queue<BalancePlayer>(others);
            for (var i = 0; i < 10; i++)
            {
                slots[i] ??= rest.Dequeue(); // diğerleri her iki durumda da aynı hatlarda
            }

            var problem = Problem(5, players);
            return CostOf(BalanceCriteria.Evaluate(problem, Arrange(twoOneOne, twoOneOne, slots)), BalanceCriterion.PositionFit);
        }

        // B'de sol bek sağ yerde: +0,2 → ortalamada 0,2 / 10 fark.
        Assert.Equal(0.02, FitWhenFirstDefenderOf(Team.B) - FitWhenFirstDefenderOf(Team.A), precision: 9);
    }

    [Fact]
    public void AnArrangementMustPlaceEveryPlayerOnce()
    {
        BalancePlayer[] players = [P(), P(), P()];
        var problem = Problem(2, players);
        var one = new Formation(1, 0, 0);

        Assert.Throws<ArgumentException>(() => BalanceCriteria.Evaluate(problem, Arrange(one, one, players[0], players[1], players[2])));              // eksik yer
        Assert.Throws<ArgumentException>(() => BalanceCriteria.Evaluate(problem, Arrange(one, one, players[0], players[1], players[1], null)));       // iki kez
        Assert.Throws<ArgumentException>(() => BalanceCriteria.Evaluate(problem, Arrange(one, one, players[0], players[1], null, null)));            // biri yok
        Assert.Throws<ArgumentException>(() => BalanceCriteria.Evaluate(problem, Arrange(one, one, players[0], players[1], P(), players[2])));        // yabancı
        Assert.Throws<ArgumentException>(() => BalanceCriteria.Evaluate(problem, Arrange(new Formation(0, 1, 0), one, players[0], players[1], players[2], null))); // izin yok
    }

    [Fact]
    public void Attributes_BlendTheProfileWithRatings_LikeStrength()
    {
        // Profil: hız 2, şut 4 (diğerleri 3). Hız 3 puanla 5 ortalamalı: (3·5 + 3·2) / 6 = 3,5. Şut puansız: 4 kalır.
        AttributeScore[] assessed =
        [
            new(PlayerAttribute.Pace, 2, 0.2m), new(PlayerAttribute.Shooting, 4, 0.2m), new(PlayerAttribute.Passing, 3, 0.2m),
            new(PlayerAttribute.Technique, 3, 0.2m), new(PlayerAttribute.Defending, 3, 0.2m),
        ];

        var blended = BalanceAttributes.Blend(assessed, [new AttributeEvidence(PlayerAttribute.Pace, 3, 5), new AttributeEvidence(PlayerAttribute.Defending, 0, 1)]);

        Assert.Equal(new BalanceAttributes(3.5, 4, 3, 3, 3), blended);
    }

    [Fact]
    public void Attributes_WithoutAProfileValue_UseTheProfileAverage()
    {
        var blended = BalanceAttributes.Blend([new AttributeScore(PlayerAttribute.Pace, 4, 1m), new AttributeScore(PlayerAttribute.Shooting, 2, 0m)], []);

        Assert.Equal(new BalanceAttributes(4, 2, 3, 3, 3), blended);
        Assert.Equal(BalanceAttributes.Uniform(MatchRules.ProvisionalSkillLevel), BalanceAttributes.Blend([], []));
    }

    [Fact]
    public void AProblemMustFitTheTeams()
    {
        var one = new Formation(1, 0, 0);
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(Problem(2, [P(), P(), P(), P(), P()])));
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(new BalanceProblem(2, [P(fixedTeam: Team.A), P(fixedTeam: Team.A), P(fixedTeam: Team.A)], [])));
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(new BalanceProblem(3, [P()], [], FormationA: one)));
        var player = P();
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(Problem(2, [player, player])));
        Assert.Throws<ArgumentOutOfRangeException>(() => CompiledProblem.Of(Problem(0, [])));
        Assert.Throws<ArgumentOutOfRangeException>(() => CompiledProblem.Of(Problem(MatchRules.MaxTeamSize + 1, [])));
    }
}
