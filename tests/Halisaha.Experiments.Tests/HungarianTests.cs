namespace Halisaha.Experiments.Tests;

public sealed class HungarianTests
{
    [Fact]
    public void AKnownMatrix()
    {
        // Ahmet kalede 1, Mert defansta 2, Emre forvette 2: toplam 5, başka atama daha ucuz değil.
        double[,] cost = { { 1, 4, 6 }, { 5, 2, 7 }, { 8, 9, 2 } };

        var (total, assignment) = Hungarian.Solve(cost);

        Assert.Equal(5, total, precision: 12);
        Assert.Equal([0, 1, 2], assignment);
    }

    [Fact]
    public void MatchesBruteForce_OnRandomMatrices()
    {
        var random = new Random(4);
        for (var round = 0; round < 300; round++)
        {
            var n = 1 + random.Next(7);
            var cost = new double[n, n];
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j < n; j++)
                {
                    cost[i, j] = random.Next(4) == 0 ? 1 : Math.Round(random.NextDouble(), 2); // eşitlikler de olsun
                }
            }

            var (total, assignment) = Hungarian.Solve(cost);

            Assert.Equal(BruteForce(cost), total, precision: 9);
            Assert.Equal(n, assignment.Distinct().Count());
            Assert.Equal(total, Enumerable.Range(0, n).Sum(i => cost[i, assignment[i]]), precision: 9);
        }
    }

    [Fact]
    public void EmptyAndNonSquare()
    {
        Assert.Equal(0, Hungarian.Solve(new double[0, 0]).Cost);
        Assert.Throws<ArgumentException>(() => Hungarian.Solve(new double[2, 3]));
    }

    private static double BruteForce(double[,] cost)
    {
        var n = cost.GetLength(0);
        var order = Enumerable.Range(0, n).ToArray();
        var best = double.MaxValue;
        do
        {
            best = Math.Min(best, Enumerable.Range(0, n).Sum(i => cost[i, order[i]]));
        }
        while (ExhaustiveSearch.NextPermutation(order));

        return best;
    }
}
