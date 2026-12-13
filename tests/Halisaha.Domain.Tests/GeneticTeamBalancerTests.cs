using System.Diagnostics;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Xunit.Abstractions;
using static Halisaha.Domain.Tests.BalanceCriteriaTests;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 25: genetik algoritmayla takım dengeleme (karar 31).</summary>
public sealed class GeneticTeamBalancerTests(ITestOutputHelper output)
{
    private static readonly Position[] Field = [Position.Defender, Position.Midfielder, Position.Forward];

    /// <summary>Sentetik kadro (karar 30-1: gerçek veri yok). Aynı tohum aynı kadroyu verir.</summary>
    internal static BalanceProblem RandomProblem(int seed, int teamSize, int? players = null, int keepers = 2, int fixedGuests = 0)
    {
        var random = new Random(seed);
        var count = players ?? 2 * teamSize;
        var list = new List<BalancePlayer>();
        for (var i = 0; i < count; i++)
        {
            var primary = i < keepers ? Position.Goalkeeper : Field[random.Next(Field.Length)];
            var attributes = new BalanceAttributes(
                random.Next(1, 6), random.Next(1, 6), random.Next(1, 6), random.Next(1, 6), random.Next(1, 6));
            var secondary = random.Next(3) == 0 ? Field[random.Next(Field.Length)] : (Position?)null;
            var side = (PlayingSide)random.Next(4);
            var spots = random.Next(2) == 0 ? new[] { new PlayedSpot(Field[random.Next(Field.Length)], (PlayingSide)random.Next(1, 4)) } : [];
            var fixedTeam = i >= count - fixedGuests ? (Team?)(i % 2 == 0 ? Team.A : Team.B) : null;
            list.Add(new BalancePlayer(
                Guid.NewGuid(), fixedTeam is not null, fixedTeam is null ? primary : null, secondary, side,
                Math.Round(1 + (random.NextDouble() * 4), 2), attributes, spots, (Team)random.Next(1, 3), fixedTeam));
        }

        var pairs = new List<RecentTeammates>();
        for (var k = 0; k < count; k++)
        {
            var a = random.Next(count);
            var b = random.Next(count);
            if (a != b)
            {
                pairs.Add(new RecentTeammates(list[a].Id, list[b].Id, random.Next(1, 4)));
            }
        }

        return new BalanceProblem(teamSize, list, pairs);
    }

    [Fact]
    public void TheSameProblemAndSeed_GiveTheSameResult()
    {
        var problem = RandomProblem(1, 7);

        var first = GeneticTeamBalancer.Balance(problem, seed: 42);
        var second = GeneticTeamBalancer.Balance(problem, seed: 42);

        Assert.Equal(first.Arrangement.Slots, second.Arrangement.Slots);
        Assert.Equal(first.Arrangement.FormationA, second.Arrangement.FormationA);
        Assert.Equal(first.Arrangement.FormationB, second.Arrangement.FormationB);
        Assert.Equal(first.Score.Cost, second.Score.Cost);
    }

    [Fact]
    public void SeedOf_DependsOnlyOnTheId()
    {
        var id = Guid.Parse("0c123d39-a588-4d0a-a097-e5e39fd9c0d2");
        Assert.Equal(GeneticTeamBalancer.SeedOf(id), GeneticTeamBalancer.SeedOf(Guid.Parse(id.ToString())));
        Assert.NotEqual(GeneticTeamBalancer.SeedOf(id), GeneticTeamBalancer.SeedOf(Guid.Parse("0c123d39-a588-4d0a-a097-e5e39fd9c0d3")));
    }

    public static TheoryData<int, int, int, int> Rosters() => new()
    {
        // takım büyüklüğü, oyuncu, kaleci, sabit +1
        { 2, 4, 0, 0 },
        { 4, 7, 1, 0 },
        { 5, 10, 2, 0 },
        { 5, 9, 3, 1 },
        { 6, 12, 2, 2 },
        { 6, 8, 0, 0 },
        { 7, 13, 2, 3 },
        { 8, 16, 4, 0 },
        { 11, 22, 2, 2 },
        { 11, 15, 1, 0 },
    };

    [Theory]
    [MemberData(nameof(Rosters))]
    public void TheHardRulesAlwaysHold(int teamSize, int players, int keepers, int fixedGuests)
    {
        for (var seed = 0; seed < 5; seed++)
        {
            var problem = RandomProblem(seed, teamSize, players, keepers, fixedGuests);
            var result = GeneticTeamBalancer.Balance(problem, seed, new GeneticOptions(Population: 30, Generations: 20));
            var slots = result.Arrangement.Slots;

            Assert.Equal(2 * teamSize, slots.Count);
            Assert.Equal(problem.Players.Select(p => p.Id).Order(), slots.OfType<Guid>().Order()); // herkes bir kez
            Assert.Contains(result.Arrangement.FormationA, Formations.For(teamSize));
            Assert.Contains(result.Arrangement.FormationB, Formations.For(teamSize));

            var teamA = slots.Take(teamSize).OfType<Guid>().ToHashSet();
            var teamB = slots.Skip(teamSize).OfType<Guid>().ToHashSet();
            Assert.InRange(teamA.Count - teamB.Count, -1, 1);
            Assert.All(problem.Players.Where(p => p.FixedTeam is not null), p => Assert.Equal(p.FixedTeam, result.Arrangement.TeamOf(p.Id)));

            var keeperIds = problem.Players.Where(p => p.Primary == Position.Goalkeeper).Select(p => p.Id).ToHashSet();
            if (keeperIds.Count >= 2)
            {
                Assert.Contains(slots[0]!.Value, keeperIds);
                Assert.Contains(slots[teamSize]!.Value, keeperIds);
            }
            else if (keeperIds.Count == 1)
            {
                Assert.Contains(keeperIds.Single(), new[] { slots[0], slots[teamSize] });
            }

            Assert.Equal(problem.Players.Count(p => p.CurrentTeam != result.Arrangement.TeamOf(p.Id)), result.Moved);
        }
    }

    [Theory]
    [InlineData(2, 4, 0)]
    [InlineData(2, 3, 1)]
    [InlineData(3, 6, 2)]
    [InlineData(3, 5, 0)]
    [InlineData(4, 8, 2)]
    [InlineData(4, 7, 1)]
    public void OnSmallProblems_FindsTheTrueOptimum(int teamSize, int players, int keepers)
    {
        for (var seed = 0; seed < 4; seed++)
        {
            var problem = RandomProblem(100 + seed, teamSize, players, keepers);
            var optimum = Exhaustive(problem);

            var result = GeneticTeamBalancer.Balance(problem, seed);

            Assert.Equal(optimum, result.Score.Cost, precision: 9);
        }
    }

    [Fact]
    public void TwoIdenticalHalves_AreBalancedAlmostPerfectly()
    {
        // Ahmet ve Mert iki kaleci, geri kalanlar ikişer ikiz: kusursuz bir bölünme var. Genetik algoritma sezgisel: bazı
        // tohumlarda güçleri eşit ama pozisyonları biraz kaymış bir bölünmede kalır (düzeltmek için aynı anda iki takımlar arası
        // değişim gerekir). Güç farkı yine de sıfır olmalı ve puan çok yüksek.
        var players = new List<BalancePlayer> { P(Position.Goalkeeper, 4), P(Position.Goalkeeper, 4) };
        foreach (var (position, strength) in new[] { (Position.Defender, 2.0), (Position.Defender, 5.0), (Position.Midfielder, 3.0), (Position.Midfielder, 4.0), (Position.Forward, 1.0) })
        {
            players.Add(P(position, strength));
            players.Add(P(position, strength));
        }

        var problem = new BalanceProblem(6, players, []);
        var results = Enumerable.Range(0, 8).Select(seed => GeneticTeamBalancer.Balance(problem, seed)).ToList();

        Assert.All(results, r => Assert.Equal(0, r.Score.Criteria[0].Cost, precision: 9));
        Assert.All(results, r => Assert.True(r.Score.Total >= 95, $"{r.Score.Total}"));
        Assert.Contains(results, r => r.Score.Total == 100);
    }

    [Fact]
    public void TheOrganizersFormations_AreKept()
    {
        var problem = RandomProblem(3, 7) with { FormationA = new Formation(3, 2, 1), FormationB = new Formation(2, 2, 2) };

        var result = GeneticTeamBalancer.Balance(problem, seed: 3);

        Assert.Equal(new Formation(3, 2, 1), result.Arrangement.FormationA);
        Assert.Equal(new Formation(2, 2, 2), result.Arrangement.FormationB);
    }

    [Fact]
    public void TheBestCostNeverGetsWorse_AcrossGenerations()
    {
        var result = GeneticTeamBalancer.Balance(RandomProblem(5, 8), seed: 5);

        Assert.Equal(GeneticOptions.Default.Generations + 1, result.BestCostByGeneration.Count);
        Assert.All(result.BestCostByGeneration.Zip(result.BestCostByGeneration.Skip(1)), pair => Assert.True(pair.Second <= pair.First + 1e-12));
        Assert.Equal(result.Score.Cost, result.BestCostByGeneration[^1], precision: 12);
    }

    [Fact]
    public void LocalSearch_LeavesNoImprovingSwap()
    {
        // Nesil yok: yalnızca rastgele başlangıç + cila. Cila bittiğinde hiçbir geçerli iki yer değişimi maliyeti düşürmemeli.
        var problem = RandomProblem(11, 7, keepers: 2);
        var compiled = CompiledProblem.Of(problem);
        var result = GeneticTeamBalancer.Balance(problem, seed: 11, new GeneticOptions(Population: 10, Generations: 0));
        var slots = compiled.Encode(result.Arrangement);
        var formationA = compiled.IndexOf(Team.A, result.Arrangement.FormationA);
        var formationB = compiled.IndexOf(Team.B, result.Arrangement.FormationB);

        for (var i = 0; i < slots.Length; i++)
        {
            for (var j = i + 1; j < slots.Length; j++)
            {
                var swapped = (int[])slots.Clone();
                (swapped[i], swapped[j]) = (swapped[j], swapped[i]);
                if (!GeneticTeamBalancer.Repair(compiled, (int[])swapped.Clone()))
                {
                    Assert.True(compiled.Cost(formationA, formationB, swapped) >= result.Score.Cost - 1e-12, $"{i}↔{j}");
                }
            }
        }
    }

    [Fact]
    public void ElevenASide_IsFastEnoughForARequest()
    {
        var problem = RandomProblem(9, 11, keepers: 2, fixedGuests: 1);
        GeneticTeamBalancer.Balance(problem, seed: 1, new GeneticOptions(Population: 10, Generations: 2)); // ısınma

        var watch = Stopwatch.StartNew();
        var result = GeneticTeamBalancer.Balance(problem, seed: 9);
        watch.Stop();

        output.WriteLine($"11'e 11: {watch.ElapsedMilliseconds} ms, puan {result.Score.Total}");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void BadOptions_AreRejected()
    {
        var problem = RandomProblem(1, 2, 4, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneticTeamBalancer.Balance(problem, 0, new GeneticOptions(Population: 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneticTeamBalancer.Balance(problem, 0, new GeneticOptions(Elites: 100)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneticTeamBalancer.Balance(problem, 0, new GeneticOptions(MutationRate: 1.5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneticTeamBalancer.Balance(problem, 0, new GeneticOptions(TournamentSize: 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeneticTeamBalancer.Balance(problem, 0, new GeneticOptions(Starts: 0)));
    }

    [Fact]
    public void SeveralStarts_KeepTheBestStart_TheEarliestOnATie()
    {
        // Dört bağımsız başlangıç (D7): sonuç, tek başlangıçlı koşuların en iyisi; eşitlikte önceki başlangıç.
        for (var roster = 0; roster < 6; roster++)
        {
            var problem = RandomProblem(400 + roster, 7, keepers: 2, fixedGuests: roster % 2);
            const int seed = 17;
            var single = new GeneticOptions(Population: 30, Generations: 30, Starts: 1);
            var singles = Enumerable.Range(0, 4).Select(start => GeneticTeamBalancer.Balance(problem, GeneticTeamBalancer.StartSeed(seed, start), single)).ToList();
            var winner = singles.First(r => r.Score.Cost <= singles.Min(x => x.Score.Cost) + 1e-12);

            var result = GeneticTeamBalancer.Balance(problem, seed, single with { Starts = 4 });

            Assert.Equal(winner.Score.Cost, result.Score.Cost, precision: 12);
            Assert.Equal(winner.Arrangement.Slots, result.Arrangement.Slots);
            Assert.Equal(winner.BestCostByGeneration, result.BestCostByGeneration);
        }
    }

    [Fact]
    public void OnATie_TheFirstStartWins()
    {
        // Altı ikiz orta saha: en iyi maliyet her başlangıçta aynı, ama ikizlerin yerleri başlangıçtan başlangıca değişir.
        var problem = new BalanceProblem(3, [.. Enumerable.Range(0, 6).Select(_ => P(Position.Midfielder, 3))], []);
        var single = new GeneticOptions(Population: 10, Generations: 5, Starts: 1);
        var singles = Enumerable.Range(0, 4).Select(start => GeneticTeamBalancer.Balance(problem, GeneticTeamBalancer.StartSeed(8, start), single)).ToList();
        Assert.All(singles, r => Assert.Equal(singles[0].Score.Cost, r.Score.Cost, precision: 12));
        Assert.Contains(singles, r => !r.Arrangement.Slots.SequenceEqual(singles[0].Arrangement.Slots));

        var result = GeneticTeamBalancer.Balance(problem, 8, single with { Starts = 4 });

        Assert.Equal(singles[0].Arrangement.Slots, result.Arrangement.Slots);
    }

    [Fact]
    public void TheFirstStart_UsesTheSeedItself()
    {
        var problem = RandomProblem(41, 6);
        var options = new GeneticOptions(Population: 20, Generations: 10, Starts: 1);

        Assert.Equal(5, GeneticTeamBalancer.StartSeed(5, 0));
        Assert.NotEqual(GeneticTeamBalancer.StartSeed(5, 1), GeneticTeamBalancer.StartSeed(6, 0));
        Assert.Equal(GeneticTeamBalancer.Balance(problem, 5, options).Arrangement.Slots, GeneticTeamBalancer.Balance(problem, GeneticTeamBalancer.StartSeed(5, 0), options).Arrangement.Slots);
        Assert.Equal(4, GeneticOptions.Default.Starts);
    }

    [Fact]
    public void Repair_PutsTheKeeperInGoal_AndSplitsTwoKeepers()
    {
        // 2'ye 2: yerler [A kale, A saha, B kale, B saha]. İki kaleci de A'da; B'de iki saha oyuncusu.
        var keeper1 = P(Position.Goalkeeper);
        var keeper2 = P(Position.Goalkeeper);
        var compiled = CompiledProblem.Of(new BalanceProblem(2, [P(), keeper1, keeper2, P()], []));
        int[] slots = [1, 2, 0, 3];

        Assert.True(GeneticTeamBalancer.Repair(compiled, slots));
        Assert.Equal(1, slots[0]);
        Assert.Equal(2, slots[2]);
        Assert.False(GeneticTeamBalancer.Repair(compiled, slots)); // artık geçerli
    }

    /// <summary>
    /// Bütün permütasyonlar ve dizilişler; yalnızca geçerli (onarımın değiştirmediği) çözümler. <paramref name="weights"/>
    /// boşsa ürünün ağırlıkları.
    /// </summary>
    internal static double Exhaustive(BalanceProblem problem, IReadOnlyList<double>? weights = null)
    {
        var compiled = CompiledProblem.Of(problem, weights);
        var best = double.MaxValue;
        var slots = Enumerable.Range(0, compiled.SlotCount).ToArray();
        do
        {
            if (GeneticTeamBalancer.Repair(compiled, (int[])slots.Clone()))
            {
                continue;
            }

            for (var a = 0; a < compiled.FormationsA.Count; a++)
            {
                for (var b = 0; b < compiled.FormationsB.Count; b++)
                {
                    best = Math.Min(best, compiled.Cost(a, b, slots));
                }
            }
        }
        while (NextPermutation(slots));

        return best;
    }

    private static bool NextPermutation(int[] values)
    {
        var i = values.Length - 2;
        while (i >= 0 && values[i] >= values[i + 1])
        {
            i--;
        }

        if (i < 0)
        {
            return false;
        }

        var j = values.Length - 1;
        while (values[j] <= values[i])
        {
            j--;
        }

        (values[i], values[j]) = (values[j], values[i]);
        Array.Reverse(values, i + 1, values.Length - i - 1);
        return true;
    }
}
