using Halisaha.Domain.Rules;

namespace Halisaha.Experiments.Tests;

public sealed class Nsga2Tests
{
    [Fact]
    public void Dominates_NeedsNoWorseAndOneBetter()
    {
        Assert.True(Nsga2.Dominates([0.1, 0.2], [0.1, 0.3]));
        Assert.False(Nsga2.Dominates([0.1, 0.2], [0.1, 0.2])); // eşit: baskın değil
        Assert.False(Nsga2.Dominates([0.1, 0.4], [0.2, 0.3])); // takas
        Assert.False(Nsga2.Dominates([0.2, 0.3], [0.1, 0.4]));
    }

    [Fact]
    public void NonDominatedRanks_PeelTheFronts()
    {
        // Ahmet (0,0) herkese baskın; Mert (1,2) ve Emre (2,1) takas; Can (3,3) en arkada.
        IReadOnlyList<double>[] costs = [[3, 3], [1, 2], [0, 0], [2, 1]];

        Assert.Equal([2, 1, 0, 1], Nsga2.NonDominatedRanks(costs));
    }

    [Fact]
    public void CrowdingDistance_EndsAreInfinite_MiddleSumsNormalisedGaps()
    {
        IReadOnlyList<double>[] front = [[0, 4], [1, 3], [4, 0], [3, 1]];

        var distances = Nsga2.CrowdingDistances(front);

        Assert.True(double.IsPositiveInfinity(distances[0]));
        Assert.True(double.IsPositiveInfinity(distances[2]));
        Assert.Equal((3.0 / 4) + (3.0 / 4), distances[1], precision: 12); // komşular 0 ve 3; her eksende 3/4
        Assert.Equal((3.0 / 4) + (3.0 / 4), distances[3], precision: 12);
    }

    [Fact]
    public void TheFront_IsValid_MutuallyNonDominated_AndRepeatable()
    {
        var problem = SyntheticRosters.Create(9, RosterSpec.Full(6));
        var options = new Nsga2Options(Population: 40, Generations: 30);
        var compiled = CompiledProblem.Of(problem);

        var front = Nsga2.Run(problem, 3, options);

        Assert.NotEmpty(front);
        Assert.All(front, p =>
        {
            Assert.Equal(0, GeneticTeamBalancer.RepairCount(compiled, [.. p.Slots]));
            var formationA = compiled.IndexOf(Halisaha.Domain.Enums.Team.A, p.FormationA);
            var formationB = compiled.IndexOf(Halisaha.Domain.Enums.Team.B, p.FormationB);
            Assert.Equal(compiled.Costs(formationA, formationB, [.. p.Slots]), p.Costs);
            Assert.Equal(compiled.Cost(formationA, formationB, [.. p.Slots]), p.WeightedCost, precision: 12);
        });
        Assert.All(front, p => Assert.DoesNotContain(front, q => Nsga2.Dominates(q.Costs, p.Costs)));
        Assert.Equal(front.Select(p => p.WeightedCost), Nsga2.Run(problem, 3, options).Select(p => p.WeightedCost));
    }
}
