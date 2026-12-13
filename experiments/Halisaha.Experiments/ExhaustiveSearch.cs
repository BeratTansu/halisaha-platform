using Halisaha.Domain.Rules;

namespace Halisaha.Experiments;

/// <summary>
/// Tam arama: bütün yer permütasyonları × iki takımın bütün dizilişleri; yalnızca sert kuralları sağlayan (onarımın
/// değiştirmediği) çözümler. Gerçek en iyiyi verir ama (2n)! büyür: 5'e 5'te 3,6 milyon permütasyon, 6'ya 6'da 479 milyon.
/// D1 bunu 5'e 5'e kadar referans olarak kullanır.
/// </summary>
public static class ExhaustiveSearch
{
    public const int MaxTeamSize = 5;

    public static double Optimum(BalanceProblem problem, IReadOnlyList<double>? weights = null)
    {
        ArgumentNullException.ThrowIfNull(problem);
        if (problem.TeamSize > MaxTeamSize)
        {
            throw new ArgumentException($"Exhaustive search is limited to {MaxTeamSize}-a-side.", nameof(problem));
        }

        var compiled = CompiledProblem.Of(problem, weights);
        var best = double.MaxValue;
        var slots = Enumerable.Range(0, compiled.SlotCount).ToArray();
        var scratch = new int[slots.Length];
        do
        {
            Array.Copy(slots, scratch, slots.Length);
            if (GeneticTeamBalancer.Repair(compiled, scratch))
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

    /// <summary>Sözlük sırasında bir sonraki permütasyon; son permütasyondaysa <c>false</c>.</summary>
    internal static bool NextPermutation(int[] values)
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
