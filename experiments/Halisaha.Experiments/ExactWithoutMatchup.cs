using System.Numerics;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Experiments;

/// <summary>
/// D6: hat eşleşmesi yokken kesin yöntem. Hat eşleşmesi (ölçüt 3) iki takımın yerleşimini birbirine bağlar; o çıkınca problem
/// parçalanır:
/// <list type="number">
/// <item>Bölüşüm: A takımına giren n kişinin bütün seçimleri (7'ye 7'de C(14, 7) = 3432). Güç ve çeşitlilik yalnızca buna bağlı.</item>
/// <item>Her takım için kaleci seçimi ve diziliş: kale dışındakilerin yerleri bir atama problemi (pozisyon uyumu yalnızca kişiye ve
/// yere bağlı), Macar algoritmasıyla kesin çözülür.</item>
/// <item>Özellik dengesi kale dışındakilere bağlı: iki takımın kaleci seçimleri birlikte denenir.</item>
/// </list>
/// Sert kurallar GA'nın onarımıyla aynı: en az iki kaleci varsa her takımda bir; takımda kaleci varsa kalede kaleci.
/// Yalnızca dolu kadro ve sabit +1'siz problemler (deneyin kapsamı).
/// </summary>
public static class ExactWithoutMatchup
{
    private const int MatchupCriterion = 2;

    public static double Optimum(BalanceProblem problem, IReadOnlyList<double> weights)
    {
        ArgumentNullException.ThrowIfNull(problem);
        ArgumentNullException.ThrowIfNull(weights);
        if (weights.Count != BalanceCriteria.Weights.Count || weights[MatchupCriterion] != 0)
        {
            throw new ArgumentException("The exact method needs the line matchup weight to be zero.", nameof(weights));
        }

        var n = problem.TeamSize;
        if (problem.Players.Count != 2 * n || problem.Players.Any(p => p.FixedTeam is not null) || n < 2 || 2 * n > 30)
        {
            throw new ArgumentException("The exact method covers full rosters without fixed guests.", nameof(problem));
        }

        var compiled = CompiledProblem.Of(problem, weights);
        var total = weights.Sum();
        var keepers = Enumerable.Range(0, 2 * n).Count(p => compiled.IsKeeper[p]);
        var cache = new Dictionary<(int Team, int Mask), TeamOptions>();

        var best = double.MaxValue;
        var all = (1 << (2 * n)) - 1;
        for (var maskA = 0; maskA <= all; maskA++)
        {
            if (BitOperations.PopCount((uint)maskA) != n)
            {
                continue;
            }

            var maskB = all & ~maskA;
            var keepersA = Count(maskA, compiled.IsKeeper);
            var keepersB = keepers - keepersA;
            if (keepers >= 2 && (keepersA == 0 || keepersB == 0))
            {
                continue;
            }

            var a = Options(compiled, cache, Team.A, maskA);
            var b = Options(compiled, cache, Team.B, maskB);

            double strengthA = 0, strengthB = 0;
            for (var p = 0; p < 2 * n; p++)
            {
                if ((maskA & (1 << p)) != 0)
                {
                    strengthA += compiled.Strength[p];
                }
                else
                {
                    strengthB += compiled.Strength[p];
                }
            }

            var strength = Math.Min(1, Math.Abs(strengthA - strengthB) / n);
            var variety = Variety(compiled, maskA, maskB);
            foreach (var ga in a.Choices)
            {
                foreach (var gb in b.Choices)
                {
                    var fit = (ga.Fit + gb.Fit) / (2 * n);
                    var attributes = AttributeCost(ga.Attributes, gb.Attributes, n - 1);
                    var cost = ((weights[0] * strength) + (weights[1] * fit) + (weights[3] * attributes) + (weights[4] * variety)) / total;
                    best = Math.Min(best, cost);
                }
            }
        }

        return best;
    }

    private sealed record Choice(double Fit, double[] Attributes);

    private sealed record TeamOptions(IReadOnlyList<Choice> Choices);

    private static TeamOptions Options(CompiledProblem compiled, Dictionary<(int, int), TeamOptions> cache, Team team, int mask)
    {
        if (cache.TryGetValue(((int)team, mask), out var known))
        {
            return known;
        }

        var members = Enumerable.Range(0, compiled.PlayerCount).Where(p => (mask & (1 << p)) != 0).ToList();
        var teamKeepers = members.Where(p => compiled.IsKeeper[p]).ToList();
        var goalies = teamKeepers.Count > 0 ? teamKeepers : members;
        var formations = team == Team.A ? compiled.FormationsA : compiled.FormationsB;
        var layouts = formations.Select(f => FieldSlots(team, f)).ToList();

        var choices = new List<Choice>();
        foreach (var goalie in goalies)
        {
            var field = members.Where(p => p != goalie).ToList();
            var bestFit = double.MaxValue;
            foreach (var slots in layouts)
            {
                var cost = new double[field.Count, slots.Count];
                for (var i = 0; i < field.Count; i++)
                {
                    for (var s = 0; s < slots.Count; s++)
                    {
                        cost[i, s] = compiled.Fit[field[i], CompiledProblem.Key(slots[s].Line, slots[s].Side)];
                    }
                }

                bestFit = Math.Min(bestFit, Hungarian.Solve(cost).Cost);
            }

            var attributes = new double[BalanceAttributes.Count];
            foreach (var p in field)
            {
                for (var k = 0; k < attributes.Length; k++)
                {
                    attributes[k] += compiled.Attributes[p, k];
                }
            }

            var keeperFit = compiled.Fit[goalie, CompiledProblem.Key(Position.Goalkeeper, PlayingSide.Center)];
            choices.Add(new Choice(keeperFit + bestFit, attributes));
        }

        var options = new TeamOptions(choices);
        cache[((int)team, mask)] = options;
        return options;
    }

    /// <summary>Bir dizilişte kale dışındaki yerler: hat ve takımın kendi tarafı (ürünün sırasıyla aynı).</summary>
    internal static IReadOnlyList<(Position Line, PlayingSide Side)> FieldSlots(Team team, Formation formation)
    {
        var slots = new List<(Position, PlayingSide)>();
        foreach (var line in new[] { Position.Defender, Position.Midfielder, Position.Forward })
        {
            for (var order = 0; order < formation.SlotsFor(line); order++)
            {
                slots.Add((line, PlayedRoles.SideOf(team, formation, line, order)));
            }
        }

        return slots;
    }

    private static double AttributeCost(double[] sumA, double[] sumB, int fieldPlayers)
    {
        if (fieldPlayers == 0)
        {
            return 0;
        }

        var total = 0.0;
        for (var k = 0; k < sumA.Length; k++)
        {
            total += Math.Min(1, Math.Abs((sumA[k] - sumB[k]) / fieldPlayers));
        }

        return total / sumA.Length;
    }

    private static double Variety(CompiledProblem compiled, int maskA, int maskB)
    {
        if (compiled.TotalTeammates <= 0)
        {
            return 0;
        }

        var together = 0.0;
        foreach (var mask in new[] { maskA, maskB })
        {
            for (var i = 0; i < compiled.PlayerCount; i++)
            {
                if ((mask & (1 << i)) == 0)
                {
                    continue;
                }

                for (var j = i + 1; j < compiled.PlayerCount; j++)
                {
                    if ((mask & (1 << j)) != 0)
                    {
                        together += compiled.Teammates[i, j];
                    }
                }
            }
        }

        return together / compiled.TotalTeammates;
    }

    private static int Count(int mask, bool[] flags)
    {
        var count = 0;
        for (var i = 0; i < flags.Length; i++)
        {
            count += (mask & (1 << i)) != 0 && flags[i] ? 1 : 0;
        }

        return count;
    }
}
