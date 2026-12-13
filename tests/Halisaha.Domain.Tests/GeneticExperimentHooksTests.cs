using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using static Halisaha.Domain.Tests.BalanceCriteriaTests;
using static Halisaha.Domain.Tests.GeneticTeamBalancerTests;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Dilim 25 Parti 2: deneylerin kullandığı iki kanca. Ürün ikisini de kullanmaz: ağırlıklar hep 5-4-3-2-1, kurallar hep onarılır.
/// </summary>
public sealed class GeneticExperimentHooksTests
{
    private static readonly double[] ProductWeights = [5, 4, 3, 2, 1];

    [Fact]
    public void WithoutWeights_TheProductWeightsAreUsed()
    {
        var problem = RandomProblem(21, 6);
        var plain = CompiledProblem.Of(problem);
        var explicitWeights = CompiledProblem.Of(problem, ProductWeights);
        var equal = CompiledProblem.Of(problem, [1, 1, 1, 1, 1]);
        int[] slots = [.. Enumerable.Range(0, plain.SlotCount)];

        Assert.Equal(plain.Cost(0, 0, slots), explicitWeights.Cost(0, 0, slots), precision: 12);
        Assert.NotEqual(plain.Cost(0, 0, slots), equal.Cost(0, 0, slots), precision: 6);
    }

    [Fact]
    public void TheCost_IsTheWeightedAverageOfTheCriteria()
    {
        var problem = RandomProblem(22, 7);
        double[] weights = [2, 0, 0, 1, 0];
        var compiled = CompiledProblem.Of(problem, weights);
        int[] slots = [.. Enumerable.Range(0, compiled.SlotCount).Reverse()];

        var costs = compiled.Costs(1, 2, slots);

        Assert.Equal(5, costs.Length);
        Assert.Equal(((2 * costs[0]) + costs[3]) / 3, compiled.Cost(1, 2, slots), precision: 12);
        Assert.Equal(costs, compiled.Score(1, 2, slots).Criteria.Select(c => c.Cost));
    }

    [Fact]
    public void BadWeights_AreRejected()
    {
        var problem = RandomProblem(23, 3);
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(problem, [1, 1, 1, 1]));
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(problem, [1, 1, -1, 1, 1]));
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(problem, [0, 0, 0, 0, 0]));
        Assert.Throws<ArgumentException>(() => CompiledProblem.Of(problem, [1, double.NaN, 1, 1, 1]));
        Assert.Throws<ArgumentException>(() => GeneticTeamBalancer.Balance(problem, 0, new GeneticOptions { Weights = [1, 2] }));
    }

    [Theory]
    [InlineData(3, 6, 2)]
    [InlineData(4, 7, 1)]
    public void WithOtherWeights_FindsTheOptimumOfThoseWeights(int teamSize, int players, int keepers)
    {
        double[] noMatchup = [5, 4, 0, 2, 1];
        for (var seed = 0; seed < 3; seed++)
        {
            var problem = RandomProblem(200 + seed, teamSize, players, keepers);
            var optimum = Exhaustive(problem, noMatchup);

            var result = GeneticTeamBalancer.Balance(problem, seed, new GeneticOptions { Weights = noMatchup });

            Assert.Equal(optimum, result.Score.Cost, precision: 9);
            Assert.NotEqual(Exhaustive(problem), optimum, precision: 9); // başka ağırlıkla başka bir optimum
        }
    }

    [Theory]
    [InlineData(5, 10, 2, 0)]
    [InlineData(6, 11, 3, 2)]
    [InlineData(7, 13, 2, 3)]
    [InlineData(11, 15, 1, 0)]
    public void PenaltyMode_StillReturnsAValidArrangement(int teamSize, int players, int keepers, int fixedGuests)
    {
        for (var seed = 0; seed < 4; seed++)
        {
            var problem = RandomProblem(300 + seed, teamSize, players, keepers, fixedGuests);
            var compiled = CompiledProblem.Of(problem);

            // Nesilsiz ve cilasız: en iyi, rastgele (çoğu bozuk) başlangıçlardan biri; yine de onarılmış dönmeli.
            foreach (var (generations, localSearch) in new[] { (20, true), (20, false), (0, false) })
            {
                var options = new GeneticOptions(Population: generations == 0 ? 3 : 30, Generations: generations, LocalSearch: localSearch) { Penalty = true };
                var result = GeneticTeamBalancer.Balance(problem, seed, options);
                var slots = compiled.Encode(result.Arrangement);

                Assert.Equal(0, GeneticTeamBalancer.RepairCount(compiled, slots));
                Assert.True(result.Score.Cost <= 1, $"{result.Score.Cost}"); // ceza puana girmez
            }
        }
    }

    [Fact]
    public void PenaltyMode_PrefersValidSolutions_DuringTheSearch()
    {
        // Ceza modunda bozuk çözüm de nesilden nesile taşınır; en iyinin maliyeti 1'in altına indiyse geçerli bir çözüm bulunmuştur.
        var problem = RandomProblem(31, 7, keepers: 2, fixedGuests: 2);

        var result = GeneticTeamBalancer.Balance(problem, 31, new GeneticOptions(LocalSearch: false) { Penalty = true });

        Assert.True(result.BestCostByGeneration[0] >= result.BestCostByGeneration[^2]);
        Assert.True(result.BestCostByGeneration[^2] < GeneticTeamBalancer.PenaltyPerSwap, $"{result.BestCostByGeneration[^2]}");
    }

    [Fact]
    public void PenalizedCost_AddsOnePerSwap_AndLeavesTheSolutionAsItIs()
    {
        var compiled = CompiledProblem.Of(new BalanceProblem(2, [P(), P(Position.Goalkeeper), P(Position.Goalkeeper), P()], []));
        int[] broken = [1, 2, 0, 3];
        int[] valid = [1, 3, 2, 0];

        Assert.Equal(compiled.Cost(0, 0, broken) + 2, GeneticTeamBalancer.PenalizedCost(compiled, 0, 0, broken), precision: 12);
        Assert.Equal([1, 2, 0, 3], broken);
        Assert.Equal(compiled.Cost(0, 0, valid), GeneticTeamBalancer.PenalizedCost(compiled, 0, 0, valid), precision: 12);
    }

    [Fact]
    public void RepairCount_CountsTheSwaps()
    {
        // 2'ye 2: yerler [A kale, A saha, B kale, B saha]. İki kaleci de A'da: biri B'ye (1), B'de kaleye (2).
        var compiled = CompiledProblem.Of(new BalanceProblem(2, [P(), P(Position.Goalkeeper), P(Position.Goalkeeper), P()], []));
        int[] slots = [1, 2, 0, 3];

        Assert.Equal(2, GeneticTeamBalancer.RepairCount(compiled, slots));
        Assert.Equal([1, 3, 2, 0], slots);
        Assert.Equal(0, GeneticTeamBalancer.RepairCount(compiled, slots));
    }
}
