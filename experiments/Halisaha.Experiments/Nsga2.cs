using Halisaha.Domain.Rules;

namespace Halisaha.Experiments;

public sealed record Nsga2Options(int Population = 100, int Generations = 200, double CrossoverRate = 0.9, double MutationRate = 0.2);

/// <summary>Cephedeki bir çözüm: beş ölçütün maliyeti (önem sırasıyla) ve ürünün ağırlıklarıyla toplam maliyeti.</summary>
public sealed record ParetoPoint(IReadOnlyList<double> Costs, double WeightedCost, Formation FormationA, Formation FormationB, IReadOnlyList<int> Slots);

/// <summary>
/// NSGA-II (Deb ve ark. 2002), yalnızca deneyde (D4): beş ölçütü tek sayıya indirmeden, hiçbirinde ötekinden kötü olmayan
/// çözümlerin cephesini arar. Kromozom, onarım ve operatörler ürünün GA'sıyla aynı (OX, değiştir / üçlü döndür / diziliş);
/// fark seçimde: maliyet yerine baskınlık sırası, eşitlikte kalabalık mesafesi (seyrek bölgedeki çözüm tercih edilir).
/// </summary>
public static class Nsga2
{
    public static IReadOnlyList<ParetoPoint> Run(BalanceProblem problem, int seed, Nsga2Options? options = null)
    {
        options ??= new Nsga2Options();
        var compiled = CompiledProblem.Of(problem);
        var random = new Random(seed);
        var slotCount = compiled.SlotCount;

        Individual Evaluate(Individual individual)
        {
            GeneticTeamBalancer.Repair(compiled, individual.Slots);
            individual.Costs = compiled.Costs(individual.FormationA, individual.FormationB, individual.Slots);
            return individual;
        }

        Individual RandomIndividual()
        {
            var slots = Enumerable.Range(0, slotCount).ToArray();
            random.Shuffle(slots);
            return new Individual(random.Next(compiled.FormationsA.Count), random.Next(compiled.FormationsB.Count), slots);
        }

        var population = Enumerable.Range(0, options.Population).Select(_ => Evaluate(RandomIndividual())).ToList();
        Rank(population);
        for (var generation = 0; generation < options.Generations; generation++)
        {
            var offspring = new List<Individual>(options.Population);
            while (offspring.Count < options.Population)
            {
                var first = Tournament(random, population);
                var second = Tournament(random, population);
                var child = random.NextDouble() < options.CrossoverRate ? Crossover(random, first, second, slotCount) : first.Copy();
                if (random.NextDouble() < options.MutationRate)
                {
                    Mutate(random, child, compiled.FormationsA.Count, compiled.FormationsB.Count);
                }

                offspring.Add(Evaluate(child));
            }

            population = Survive([.. population, .. offspring], options.Population);
        }

        var weighted = CompiledProblem.Of(problem);
        return [.. population
            .Where(i => i.Rank == 0)
            .GroupBy(i => string.Join(',', i.Costs.Select(c => Math.Round(c, 9))))
            .Select(g => g.First())
            .Select(i => new ParetoPoint(i.Costs, weighted.Cost(i.FormationA, i.FormationB, i.Slots),
                compiled.FormationsA[i.FormationA], compiled.FormationsB[i.FormationB], i.Slots))
            .OrderBy(p => p.WeightedCost)];
    }

    /// <summary><paramref name="a"/>, <paramref name="b"/>'ye baskın mı: hiçbir ölçütte kötü değil, en az birinde iyi.</summary>
    public static bool Dominates(IReadOnlyList<double> a, IReadOnlyList<double> b, double epsilon = 1e-12)
    {
        var better = false;
        for (var k = 0; k < a.Count; k++)
        {
            if (a[k] > b[k] + epsilon)
            {
                return false;
            }

            better |= a[k] < b[k] - epsilon;
        }

        return better;
    }

    /// <summary>Hızlı baskınsız sıralama: her çözümün cephe numarası (0 = kimsenin baskın olmadığı cephe).</summary>
    internal static int[] NonDominatedRanks(IReadOnlyList<IReadOnlyList<double>> costs)
    {
        var count = costs.Count;
        var dominatedBy = new int[count];
        var dominates = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        var ranks = new int[count];
        var front = new List<int>();
        for (var p = 0; p < count; p++)
        {
            for (var q = 0; q < count; q++)
            {
                if (Dominates(costs[p], costs[q]))
                {
                    dominates[p].Add(q);
                }
                else if (Dominates(costs[q], costs[p]))
                {
                    dominatedBy[p]++;
                }
            }

            if (dominatedBy[p] == 0)
            {
                front.Add(p);
            }
        }

        var rank = 0;
        while (front.Count > 0)
        {
            var next = new List<int>();
            foreach (var p in front)
            {
                ranks[p] = rank;
                foreach (var q in dominates[p])
                {
                    if (--dominatedBy[q] == 0)
                    {
                        next.Add(q);
                    }
                }
            }

            rank++;
            front = next;
        }

        return ranks;
    }

    /// <summary>Kalabalık mesafesi: bir cephedeki her çözümün komşularına uzaklığı; uçlar sonsuz.</summary>
    internal static double[] CrowdingDistances(IReadOnlyList<IReadOnlyList<double>> front)
    {
        var count = front.Count;
        var distances = new double[count];
        if (count == 0)
        {
            return distances;
        }

        for (var k = 0; k < front[0].Count; k++)
        {
            var order = Enumerable.Range(0, count).OrderBy(i => front[i][k]).ToArray();
            var min = front[order[0]][k];
            var max = front[order[^1]][k];
            distances[order[0]] = distances[order[^1]] = double.PositiveInfinity;
            if (max - min <= 0)
            {
                continue;
            }

            for (var i = 1; i < count - 1; i++)
            {
                distances[order[i]] += (front[order[i + 1]][k] - front[order[i - 1]][k]) / (max - min);
            }
        }

        return distances;
    }

    private static void Rank(List<Individual> population)
    {
        var ranks = NonDominatedRanks([.. population.Select(i => (IReadOnlyList<double>)i.Costs)]);
        for (var i = 0; i < population.Count; i++)
        {
            population[i].Rank = ranks[i];
        }

        foreach (var front in population.GroupBy(i => i.Rank))
        {
            var members = front.ToList();
            var distances = CrowdingDistances([.. members.Select(i => (IReadOnlyList<double>)i.Costs)]);
            for (var i = 0; i < members.Count; i++)
            {
                members[i].Crowding = distances[i];
            }
        }
    }

    private static List<Individual> Survive(List<Individual> combined, int size)
    {
        Rank(combined);
        return [.. combined.OrderBy(i => i.Rank).ThenByDescending(i => i.Crowding).Take(size)];
    }

    /// <summary>İkili turnuva: düşük cephe; aynı cephede daha seyrek bölgedeki.</summary>
    private static Individual Tournament(Random random, List<Individual> population)
    {
        var a = population[random.Next(population.Count)];
        var b = population[random.Next(population.Count)];
        return a.Rank != b.Rank ? (a.Rank < b.Rank ? a : b) : (a.Crowding >= b.Crowding ? a : b);
    }

    private static Individual Crossover(Random random, Individual first, Individual second, int slotCount)
    {
        var start = random.Next(slotCount);
        var end = random.Next(start, slotCount);
        var child = new int[slotCount];
        var taken = new bool[slotCount];
        for (var i = start; i <= end; i++)
        {
            child[i] = first.Slots[i];
            taken[child[i]] = true;
        }

        var write = (end + 1) % slotCount;
        for (var k = 0; k < slotCount; k++)
        {
            var value = second.Slots[(end + 1 + k) % slotCount];
            if (taken[value])
            {
                continue;
            }

            child[write] = value;
            taken[value] = true;
            write = (write + 1) % slotCount;
        }

        return new Individual(random.Next(2) == 0 ? first.FormationA : second.FormationA, random.Next(2) == 0 ? first.FormationB : second.FormationB, child);
    }

    private static void Mutate(Random random, Individual individual, int formationsA, int formationsB)
    {
        var slots = individual.Slots;
        var roll = random.NextDouble();
        if (roll < 0.3 && (formationsA > 1 || formationsB > 1))
        {
            if (formationsA > 1 && (formationsB == 1 || random.Next(2) == 0))
            {
                individual.FormationA = (individual.FormationA + 1 + random.Next(formationsA - 1)) % formationsA;
            }
            else
            {
                individual.FormationB = (individual.FormationB + 1 + random.Next(formationsB - 1)) % formationsB;
            }

            return;
        }

        var i = random.Next(slots.Length);
        var j = (i + 1 + random.Next(slots.Length - 1)) % slots.Length;
        if (roll < 0.5 && slots.Length >= 3)
        {
            int k;
            do
            {
                k = random.Next(slots.Length);
            }
            while (k == i || k == j);

            (slots[j], slots[k], slots[i]) = (slots[i], slots[j], slots[k]);
            return;
        }

        (slots[i], slots[j]) = (slots[j], slots[i]);
    }

    private sealed class Individual(int formationA, int formationB, int[] slots)
    {
        public int FormationA { get; set; } = formationA;

        public int FormationB { get; set; } = formationB;

        public int[] Slots { get; } = slots;

        public double[] Costs { get; set; } = [];

        public int Rank { get; set; }

        public double Crowding { get; set; }

        public Individual Copy() => new(FormationA, FormationB, (int[])Slots.Clone());
    }
}
