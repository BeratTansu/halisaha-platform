namespace Halisaha.Experiments.Tests;

public sealed class RunnerTests
{
    [Fact]
    public void Csv_UsesADotAndQuotesWhatNeedsIt()
    {
        var csv = new Csv("name", "value", "hit");
        csv.Row("Ahmet, kaleci", 0.125, true);
        csv.Row("\"Mert\"", 2, false);

        Assert.Equal("name,value,hit\n\"Ahmet, kaleci\",0.125,1\n\"\"\"Mert\"\"\",2,0\n", csv.ToString());
        Assert.Equal(2, csv.Rows);
        Assert.Throws<ArgumentException>(() => csv.Row("tek"));
    }

    [Fact]
    public void Percentile_Interpolates()
    {
        double[] sorted = [1, 2, 3, 4];

        Assert.Equal(1, Experiments.Percentile(sorted, 0));
        Assert.Equal(2.5, Experiments.Percentile(sorted, 0.5));
        Assert.Equal(4, Experiments.Percentile(sorted, 1));
    }

    [Theory]
    [InlineData(5, "5'e 5")]
    [InlineData(6, "6'ya 6")]
    [InlineData(7, "7'ye 7")]
    [InlineData(9, "9'a 9")]
    [InlineData(11, "11'e 11")]
    public void Versus_UsesTheTurkishSuffix(int size, string expected) => Assert.Equal(expected, Experiments.Versus(size));

    [Fact]
    public void D8_SyntheticPool_IsSeeded_AndItsEdgesFollowTheRules()
    {
        var first = SyntheticPool.Create(27, 120, 30);
        var again = SyntheticPool.Create(27, 120, 30);

        Assert.Equal(first.Edges, again.Edges);
        Assert.NotEmpty(first.Edges);
        Assert.All(first.Edges, e => Assert.True(e.Fit >= Halisaha.Domain.Rules.MatchFit.AvailablePoints)); // herkes müsait
        Assert.NotEmpty(first.KeeperlessMatches);
    }

    [Fact]
    public void D8_DuplicatedHungarian_CanPutAPlayerTwiceIntoOneMatch()
    {
        // Ahmet tek oyuncu, maçta iki eksik: çoğaltmalı Macar iki kopyasını da aynı maça koyar; ürünün akışı koymaz.
        var ahmet = Guid.NewGuid();
        var match = Guid.NewGuid();
        var pool = new PoolInstance(
            [new Halisaha.Domain.Rules.PoolMatch(match, 2)], [new Halisaha.Domain.Rules.PoolPlayer(ahmet, 0)],
            [new Halisaha.Domain.Rules.PoolEdge(match, ahmet, 70)], new HashSet<Guid> { match }, new HashSet<Guid> { ahmet });

        Assert.Equal(1, Experiments.DuplicatedHungarianDoublePicks(pool));
        Assert.Single(Halisaha.Domain.Rules.PoolAssignment.Assign(pool.Matches, pool.Players, pool.Edges)[match]);
        Assert.Equal(0, Experiments.KeeperlessLeft(pool, Halisaha.Domain.Rules.PoolAssignment.Assign(pool.Matches, pool.Players, pool.Edges)));
    }

    [Fact]
    public void EveryExperiment_RunsInQuickMode_AndWritesItsFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"halisaha-experiments-{Guid.NewGuid():N}");
        try
        {
            var log = new StringWriter();
            var experiments = new Experiments(directory, quick: true, log);
            foreach (var name in Experiments.Names)
            {
                experiments.Run(name);
            }

            string[] expected =
            [
                "d1-runs.csv", "d1-summary.csv", "d1-convergence.csv", "d2-runs.csv", "d2-summary.csv", "d3-runs.csv", "d3-summary.csv",
                "d4-front.csv", "d4-summary.csv", "d4-weights.csv", "d5-runs.csv", "d5-summary.csv", "d6-runs.csv", "d6-summary.csv",
                "d7-runs.csv", "d7-summary.csv", "d8-runs.csv", "d8-summary.csv",
            ];
            Assert.All(expected, file => Assert.True(File.ReadAllLines(Path.Combine(directory, file)).Length > 1, file));
            Assert.Contains("D6", log.ToString(), StringComparison.Ordinal);

            // D1: tam arama gerçek en iyi; hiçbir GA koşusu ondan iyi olamaz.
            var gaps = File.ReadAllLines(Path.Combine(directory, "d1-runs.csv")).Skip(1).Select(l => double.Parse(l.Split(',')[6], System.Globalization.CultureInfo.InvariantCulture));
            Assert.All(gaps, g => Assert.True(g >= -1e-7, $"{g}"));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void UnknownExperiment_IsRejected() =>
        Assert.Throws<ArgumentException>(() => new Experiments(Path.GetTempPath(), quick: true, TextWriter.Null).Run("d9"));
}
