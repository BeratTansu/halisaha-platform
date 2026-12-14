using System.Diagnostics;
using Halisaha.Domain.Rules;

namespace Halisaha.Experiments;

/// <summary>
/// D1–D6 (Dilim 24 dokümanı, "Deneyler"). Her deney sentetik kadrolarla çalışır, sonuçları <c>dN-*.csv</c> olarak yazar ve kısa bir
/// özet basar. <paramref name="quick"/>: testlerin kullandığı küçük sürüm (aynı kod, az kadro).
/// Süreler <see cref="Stopwatch"/> ile, yalnızca algoritmanın çağrısı; ölçümden önce ısınma (JIT) yapılır, süre ölçülen işler sırayla koşar.
/// </summary>
public sealed class Experiments(string outputDirectory, bool quick, TextWriter log)
{
    public static readonly string[] Names = ["d1", "d2", "d3", "d4", "d5", "d6", "d7", "d8"];

    /// <summary>D4'ün ağırlık takımları (ölçüt sırası: güç, pozisyon, hat, özellik, çeşitlilik).</summary>
    public static readonly IReadOnlyList<(string Name, double[] Weights)> WeightSets =
    [
        ("urun-5-4-3-2-1", [5, 4, 3, 2, 1]),
        ("esit-1-1-1-1-1", [1, 1, 1, 1, 1]),
        ("guc-agir-10-1-1-1-1", [10, 1, 1, 1, 1]),
        ("pozisyon-agir-1-10-1-1-1", [1, 10, 1, 1, 1]),
        ("ters-1-2-3-4-5", [1, 2, 3, 4, 5]),
    ];

    private static readonly double[] NoMatchup = [5, 4, 0, 2, 1];

    /// <summary>Algoritmanın kendisi: tek başlangıç (ürün dört başlangıç kullanır, D7).</summary>
    private static readonly GeneticOptions Single = GeneticOptions.Default with { Starts = 1 };

    private static readonly string[] CriterionColumns = ["strength", "position_fit", "line_matchup", "attribute_balance", "variety"];

    public void Run(string name)
    {
        var watch = Stopwatch.StartNew();
        switch (name)
        {
            case "d1": D1(); break;
            case "d2": D2(); break;
            case "d3": D3(); break;
            case "d4": D4(); break;
            case "d5": D5(); break;
            case "d6": D6(); break;
            case "d7": D7(); break;
            case "d8": D8(); break;
            default: throw new ArgumentException($"Unknown experiment '{name}'.", nameof(name));
        }

        log.WriteLine($"{name}: {watch.Elapsed.TotalSeconds:0.0} s");
    }

    /// <summary>
    /// D1: küçük kadrolarda gerçek en iyiye uzaklık. Tek koşuda turnuva 2 ile 3 (yakınsama eğrisi bunların) ve ürün (dört
    /// bağımsız başlangıç, D7).
    /// </summary>
    private void D1()
    {
        int[] sizes = quick ? [3] : [3, 4, 5];
        var rosters = quick ? 2 : 20;
        var seeds = quick ? 2 : 10;
        var variants = new (string Name, GeneticOptions Options)[]
        {
            ("tek-turnuva-2", Single),
            ("tek-turnuva-3", Single with { TournamentSize = 3 }),
            ("urun", GeneticOptions.Default),
        };

        var runs = new Csv("size", "roster", "variant", "seed", "optimum", "cost", "gap_points", "gap_pct", "hit", "ms");
        var summary = new Csv("size", "variant", "runs", "hit_rate", "mean_gap_points", "max_gap_points", "mean_ms", "exhaustive_ms");
        var convergence = new Csv("size", "variant", "generation", "mean_gap_points", "share_at_optimum");

        foreach (var size in sizes)
        {
            var problems = Enumerable.Range(0, rosters).Select(r => SyntheticRosters.Create(1000 + (100 * size) + r, RosterSpec.Full(size))).ToList();
            var optima = new double[rosters];
            var exhaustiveMs = new double[rosters];
            Parallel.For(0, rosters, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, r =>
            {
                var watch = Stopwatch.StartNew();
                optima[r] = ExhaustiveSearch.Optimum(problems[r]);
                exhaustiveMs[r] = watch.Elapsed.TotalMilliseconds;
            });

            WarmUp(problems[0]);
            foreach (var (variant, options) in variants)
            {
                var gaps = new List<double>();
                var hits = 0;
                var times = new List<double>();
                var curves = new List<(IReadOnlyList<double> Curve, double Optimum)>();
                for (var r = 0; r < rosters; r++)
                {
                    for (var seed = 0; seed < seeds; seed++)
                    {
                        var (result, ms) = Timed(() => GeneticTeamBalancer.Balance(problems[r], seed, options));
                        var gap = result.Score.Cost - optima[r];
                        var hit = gap < 1e-9;
                        hits += hit ? 1 : 0;
                        gaps.Add(100 * gap);
                        times.Add(ms);
                        curves.Add((result.BestCostByGeneration, optima[r]));
                        runs.Row(size, r, variant, seed, optima[r], result.Score.Cost, 100 * gap, Percent(gap, optima[r]), hit, ms);
                    }
                }

                summary.Row(size, variant, gaps.Count, (double)hits / gaps.Count, gaps.Average(), gaps.Max(), times.Average(), exhaustiveMs.Average());
                var length = curves[0].Curve.Count;
                for (var g = 0; g < length; g++)
                {
                    convergence.Row(size, variant, g,
                        curves.Average(c => 100 * (c.Curve[g] - c.Optimum)),
                        curves.Count(c => c.Curve[g] - c.Optimum < 1e-9) / (double)curves.Count);
                }

                log.WriteLine($"  D1 {Versus(size)}, {variant}: en iyi %{100.0 * hits / gaps.Count:0.0}, ort. fark {gaps.Average():0.000} puan, en kötü {gaps.Max():0.000} puan, {times.Average():0} ms (tam arama {exhaustiveMs.Average():0} ms)");
            }
        }

        Save(runs, "d1-runs.csv");
        Save(summary, "d1-summary.csv");
        Save(convergence, "d1-convergence.csv");
    }

    /// <summary>D2: 5'e 5'ten 11'e 11'e süre ve kalite. Kalite, aynı kadroda çok daha uzun bir koşunun (ve bütün koşuların) en iyisine göre.</summary>
    private void D2()
    {
        int[] sizes = quick ? [5, 6] : [5, 6, 7, 8, 9, 10, 11];
        var rosters = quick ? 2 : 10;
        var seeds = quick ? 1 : 5;
        var reference = quick ? new GeneticOptions(Population: 50, Generations: 50) : new GeneticOptions(Population: 300, Generations: 1000);

        var runs = new Csv("size", "roster", "seed", "cost", "reference", "gap_points", "score", "ms");
        var summary = new Csv("size", "runs", "mean_ms", "p95_ms", "max_ms", "mean_gap_points", "max_gap_points", "share_at_reference", "mean_score");
        foreach (var size in sizes)
        {
            var problems = Enumerable.Range(0, rosters).Select(r => SyntheticRosters.Create(2000 + (100 * size) + r, RosterSpec.Full(size))).ToList();
            WarmUp(problems[0]);
            var results = new List<(int Roster, int Seed, BalanceResult Result, double Ms)>();
            for (var r = 0; r < rosters; r++)
            {
                for (var seed = 0; seed < seeds; seed++)
                {
                    var (result, ms) = Timed(() => GeneticTeamBalancer.Balance(problems[r], seed));
                    results.Add((r, seed, result, ms));
                }
            }

            var best = new double[rosters];
            Parallel.For(0, rosters, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, r =>
                best[r] = Math.Min(GeneticTeamBalancer.Balance(problems[r], 7777, reference with { Starts = 1 }).Score.Cost, results.Where(x => x.Roster == r).Min(x => x.Result.Score.Cost)));

            foreach (var (roster, seed, result, ms) in results)
            {
                runs.Row(size, roster, seed, result.Score.Cost, best[roster], 100 * (result.Score.Cost - best[roster]), result.Score.Total, ms);
            }

            var times = results.Select(x => x.Ms).Order().ToList();
            var gaps = results.Select(x => 100 * (x.Result.Score.Cost - best[x.Roster])).ToList();
            summary.Row(size, results.Count, times.Average(), Percentile(times, 0.95), times.Max(), gaps.Average(), gaps.Max(),
                gaps.Count(g => g < 1e-7) / (double)gaps.Count, results.Average(x => x.Result.Score.Total));
            log.WriteLine($"  D2 {Versus(size)}: ort. {times.Average():0} ms (p95 {Percentile(times, 0.95):0}), referansa ort. {gaps.Average():0.000} puan, ort. puan {results.Average(x => x.Result.Score.Total):0.0}");
        }

        Save(runs, "d2-runs.csv");
        Save(summary, "d2-summary.csv");
    }

    /// <summary>D3: GA ile bugünkü yöntem (Dilim 18 tam araması + yerleşim kuralı), beş ölçütte ayrı ayrı.</summary>
    private void D3()
    {
        int[] sizes = quick ? [5] : [5, 7, 11];
        var rosters = quick ? 2 : 30;
        var runs = new Csv(["size", "roster", "method", .. CriterionColumns, "total_cost", "score"]);
        var summary = new Csv("size", "criterion", "current_mean_cost", "ga_mean_cost", "current_mean_score", "ga_mean_score", "ga_better_share", "ga_worse_share");
        foreach (var size in sizes)
        {
            var pairs = new List<(BalanceScore Current, BalanceScore Genetic)>();
            for (var r = 0; r < rosters; r++)
            {
                var problem = SyntheticRosters.Create(3000 + (100 * size) + r, RosterSpec.Full(size));
                var current = BalanceCriteria.Evaluate(problem, CurrentMethod.Arrange(problem));
                var genetic = GeneticTeamBalancer.Balance(problem, r).Score;
                pairs.Add((current, genetic));
                runs.Row([size, r, "current", .. current.Criteria.Select(c => (object)c.Cost), current.Cost, current.Total]);
                runs.Row([size, r, "ga", .. genetic.Criteria.Select(c => (object)c.Cost), genetic.Cost, genetic.Total]);
            }

            for (var k = 0; k < CriterionColumns.Length; k++)
            {
                var c = pairs.Select(p => p.Current.Criteria[k].Cost).ToList();
                var g = pairs.Select(p => p.Genetic.Criteria[k].Cost).ToList();
                summary.Row(size, CriterionColumns[k], c.Average(), g.Average(), 100 * (1 - c.Average()), 100 * (1 - g.Average()),
                    pairs.Count(p => p.Genetic.Criteria[k].Cost < p.Current.Criteria[k].Cost - 1e-9) / (double)pairs.Count,
                    pairs.Count(p => p.Genetic.Criteria[k].Cost > p.Current.Criteria[k].Cost + 1e-9) / (double)pairs.Count);
            }

            summary.Row(size, "total", pairs.Average(p => p.Current.Cost), pairs.Average(p => p.Genetic.Cost),
                pairs.Average(p => p.Current.Total), pairs.Average(p => p.Genetic.Total),
                pairs.Count(p => p.Genetic.Cost < p.Current.Cost - 1e-9) / (double)pairs.Count,
                pairs.Count(p => p.Genetic.Cost > p.Current.Cost + 1e-9) / (double)pairs.Count);
            log.WriteLine($"  D3 {Versus(size)}: puan bugünkü {pairs.Average(p => p.Current.Total):0.0} → GA {pairs.Average(p => p.Genetic.Total):0.0}; " +
                string.Join(", ", CriterionColumns.Select((name, k) => $"{name} {100 * (1 - pairs.Average(p => p.Current.Criteria[k].Cost)):0}→{100 * (1 - pairs.Average(p => p.Genetic.Criteria[k].Cost)):0}")));
        }

        Save(runs, "d3-runs.csv");
        Save(summary, "d3-summary.csv");
    }

    /// <summary>
    /// D4: ağırlıklı GA'nın çözümü NSGA-II'nin cephesinin neresinde; ağırlıklar değişince sonuç nasıl değişiyor. 7'ye 7.
    /// </summary>
    private void D4()
    {
        const int size = 7;
        var rosters = quick ? 1 : 10;
        var nsga = quick ? new Nsga2Options(Population: 30, Generations: 20) : new Nsga2Options();
        var points = new Csv(["roster", "source", .. CriterionColumns, "weighted_cost", "score"]);
        var summary = new Csv("roster", "front_size", "ga_score", "best_front_score", "ga_dominated", "front_points_dominating_ga", "ga_dominates_front_points");
        var weights = new Csv(["weights", "roster", .. CriterionColumns, "product_score"]);

        for (var r = 0; r < rosters; r++)
        {
            var problem = SyntheticRosters.Create(4000 + r, RosterSpec.Full(size));
            var front = Nsga2.Run(problem, r, nsga);
            var genetic = GeneticTeamBalancer.Balance(problem, r).Score;
            var gaCosts = genetic.Criteria.Select(c => c.Cost).ToList();
            foreach (var point in front)
            {
                points.Row([r, "nsga2", .. point.Costs.Select(c => (object)c), point.WeightedCost, ScoreOf(point.WeightedCost)]);
            }

            points.Row([r, "ga", .. gaCosts.Select(c => (object)c), genetic.Cost, genetic.Total]);
            var dominating = front.Count(p => Nsga2.Dominates(p.Costs, gaCosts));
            var dominated = front.Count(p => Nsga2.Dominates(gaCosts, p.Costs));
            summary.Row(r, front.Count, genetic.Total, ScoreOf(front.Min(p => p.WeightedCost)), dominating > 0, dominating, dominated);
            log.WriteLine($"  D4 kadro {r}: cephe {front.Count} çözüm, GA puanı {genetic.Total}, cephenin en iyi ağırlıklı puanı {ScoreOf(front.Min(p => p.WeightedCost))}, GA'ya baskın {dominating}, GA'nın baskın olduğu {dominated}");

            var compiled = CompiledProblem.Of(problem);
            foreach (var (name, set) in WeightSets)
            {
                var result = GeneticTeamBalancer.Balance(problem, r, new GeneticOptions { Weights = set });
                var slots = compiled.Encode(result.Arrangement);
                var productCost = compiled.Cost(compiled.IndexOf(Halisaha.Domain.Enums.Team.A, result.Arrangement.FormationA),
                    compiled.IndexOf(Halisaha.Domain.Enums.Team.B, result.Arrangement.FormationB), slots);
                weights.Row([name, r, .. result.Score.Criteria.Select(c => (object)c.Cost), ScoreOf(productCost)]);
            }
        }

        Save(points, "d4-front.csv");
        Save(summary, "d4-summary.csv");
        Save(weights, "d4-weights.csv");
    }

    /// <summary>
    /// D5: parçaların katkısı, tek koşuda (başlangıç sayısının etkisi D7'de): tam; cilasız; seçkinciliksiz; onarım yerine ceza
    /// (cilalı ve cilasız); turnuva 3. Karşılaştırma için ürün (dört başlangıç). 7'ye 7, kadroların yarısında iki +1.
    /// </summary>
    private void D5()
    {
        const int size = 7;
        var rosters = quick ? 2 : 20;
        var seeds = quick ? 1 : 5;
        var variants = new (string Name, GeneticOptions Options)[]
        {
            ("tek-tam", Single),
            ("tek-cilasiz", Single with { LocalSearch = false }),
            ("tek-seckinciliksiz", Single with { Elites = 0 }),
            ("tek-ceza", Single with { Penalty = true }),
            ("tek-ceza-cilasiz", Single with { Penalty = true, LocalSearch = false }),
            ("tek-turnuva-3", Single with { TournamentSize = 3 }),
            ("urun", GeneticOptions.Default),
        };

        var problems = Enumerable.Range(0, rosters)
            .Select(r => SyntheticRosters.Create(5000 + r, r % 2 == 0 ? RosterSpec.Full(size) : new RosterSpec(size, 2 * size, Keepers: 2, FixedGuests: 2)))
            .ToList();
        WarmUp(problems[0]);
        var results = new List<(string Variant, int Roster, int Seed, double Cost, double Ms)>();
        foreach (var (name, options) in variants)
        {
            for (var r = 0; r < rosters; r++)
            {
                for (var seed = 0; seed < seeds; seed++)
                {
                    var (result, ms) = Timed(() => GeneticTeamBalancer.Balance(problems[r], seed, options));
                    results.Add((name, r, seed, result.Score.Cost, ms));
                }
            }
        }

        var best = Enumerable.Range(0, rosters).Select(r => results.Where(x => x.Roster == r).Min(x => x.Cost)).ToArray();
        var runs = new Csv("variant", "roster", "seed", "cost", "best_known", "gap_points", "ms");
        var summary = new Csv("variant", "runs", "share_at_best", "mean_gap_points", "median_gap_points", "p90_gap_points", "max_gap_points", "mean_ms");
        foreach (var x in results)
        {
            runs.Row(x.Variant, x.Roster, x.Seed, x.Cost, best[x.Roster], 100 * (x.Cost - best[x.Roster]), x.Ms);
        }

        foreach (var (name, _) in variants)
        {
            var mine = results.Where(x => x.Variant == name).ToList();
            var gaps = mine.Select(x => 100 * (x.Cost - best[x.Roster])).Order().ToList();
            summary.Row(name, mine.Count, gaps.Count(g => g < 1e-7) / (double)gaps.Count, gaps.Average(), Percentile(gaps, 0.5), Percentile(gaps, 0.9), gaps.Max(), mine.Average(x => x.Ms));
            log.WriteLine($"  D5 {name}: en iyide %{100.0 * gaps.Count(g => g < 1e-7) / gaps.Count:0}, ort. {gaps.Average():0.000} puan, p90 {Percentile(gaps, 0.9):0.000}, en kötü {gaps.Max():0.000}, {mine.Average(x => x.Ms):0} ms");
        }

        Save(runs, "d5-runs.csv");
        Save(summary, "d5-summary.csv");
    }

    /// <summary>D6: hat eşleşmesi yokken kesin yöntem (bölüşüm + Macar) ile aynı ağırlıklarla GA: süre ve sonuç.</summary>
    private void D6()
    {
        int[] sizes = quick ? [4] : [5, 6, 7, 8];
        var rosters = quick ? 2 : 10;
        var seeds = quick ? 1 : 5;
        var options = new GeneticOptions { Weights = NoMatchup };
        var runs = new Csv("size", "roster", "exact_cost", "exact_ms", "seed", "ga_cost", "ga_ms", "gap_points", "hit");
        var summary = new Csv("size", "rosters", "mean_exact_ms", "max_exact_ms", "mean_ga_ms", "ga_hit_rate", "mean_gap_points", "max_gap_points");
        foreach (var size in sizes)
        {
            var problems = Enumerable.Range(0, rosters).Select(r => SyntheticRosters.Create(6000 + (100 * size) + r, RosterSpec.Full(size))).ToList();
            WarmUp(problems[0]);
            ExactWithoutMatchup.Optimum(problems[0], NoMatchup);
            var exactTimes = new List<double>();
            var gaTimes = new List<double>();
            var gaps = new List<double>();
            for (var r = 0; r < rosters; r++)
            {
                var (exact, exactMs) = Timed(() => ExactWithoutMatchup.Optimum(problems[r], NoMatchup));
                exactTimes.Add(exactMs);
                for (var seed = 0; seed < seeds; seed++)
                {
                    var (result, ms) = Timed(() => GeneticTeamBalancer.Balance(problems[r], seed, options));
                    var gap = result.Score.Cost - exact;
                    gaTimes.Add(ms);
                    gaps.Add(100 * gap);
                    runs.Row(size, r, exact, exactMs, seed, result.Score.Cost, ms, 100 * gap, gap < 1e-9);
                }
            }

            var hitRate = gaps.Count(g => g < 1e-7) / (double)gaps.Count;
            summary.Row(size, rosters, exactTimes.Average(), exactTimes.Max(), gaTimes.Average(), hitRate, gaps.Average(), gaps.Max());
            log.WriteLine($"  D6 {Versus(size)}: kesin {exactTimes.Average():0} ms (en çok {exactTimes.Max():0}), GA {gaTimes.Average():0} ms, GA kesin sonucu %{100 * hitRate:0} buldu, ort. fark {gaps.Average():0.000} puan");
            if (gaps.Min() < -1e-7)
            {
                throw new InvalidOperationException("The GA beat the exact method: the exact method is wrong.");
            }
        }

        Save(runs, "d6-runs.csv");
        Save(summary, "d6-summary.csv");
    }

    /// <summary>
    /// D7 (D1–D2'nin bulgusundan): emek ayarı. Tek koşu 11'e 11'de bile 1 saniyelik bütçenin çok altında; daha büyük popülasyon,
    /// daha çok nesil ya da birkaç bağımsız başlangıç kaliteyi ne kadar artırır? 5'e 5'te gerçek en iyiye, 7'ye 7 ve 11'e 11'de
    /// bilinen en iyiye (bütün koşular + çok uzun bir koşu) göre. Ürünün dört başlangıcı bu deneyle seçildi.
    /// </summary>
    private void D7()
    {
        int[] sizes = quick ? [4] : [5, 7, 11];
        var rosters = quick ? 2 : 10;
        var seeds = quick ? 1 : 3;
        var variants = new (string Name, GeneticOptions Options)[]
        {
            ("100x200", Single),
            ("200x400", Single with { Population = 200, Generations = 400 }),
            ("100x1000", Single with { Generations = 1000 }),
            ("2x(100x200)", Single with { Starts = 2 }),
            ("4x(100x200)", Single with { Starts = 4 }),
            ("8x(100x200)", Single with { Starts = 8 }),
            ("4x(200x400)", Single with { Population = 200, Generations = 400, Starts = 4 }),
        };
        var reference = quick ? new GeneticOptions(Population: 50, Generations: 100, Starts: 1) : new GeneticOptions(Population: 400, Generations: 2000, Starts: 1);

        var runs = new Csv("size", "variant", "roster", "seed", "cost", "best_known", "gap_points", "ms");
        var summary = new Csv("size", "variant", "runs", "share_at_best", "mean_gap_points", "p90_gap_points", "max_gap_points", "mean_ms", "p95_ms");
        foreach (var size in sizes)
        {
            var problems = Enumerable.Range(0, rosters).Select(r => SyntheticRosters.Create(7000 + (100 * size) + r, RosterSpec.Full(size))).ToList();
            WarmUp(problems[0]);
            var results = new List<(string Variant, int Roster, int Seed, double Cost, double Ms)>();
            foreach (var (name, options) in variants)
            {
                for (var r = 0; r < rosters; r++)
                {
                    for (var seed = 0; seed < seeds; seed++)
                    {
                        var (result, ms) = Timed(() => GeneticTeamBalancer.Balance(problems[r], seed, options));
                        results.Add((name, r, seed, result.Score.Cost, ms));
                    }
                }
            }

            var best = new double[rosters];
            Parallel.For(0, rosters, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, r =>
                best[r] = size <= ExhaustiveSearch.MaxTeamSize
                    ? ExhaustiveSearch.Optimum(problems[r])
                    : Math.Min(GeneticTeamBalancer.Balance(problems[r], 9999, reference).Score.Cost, results.Where(x => x.Roster == r).Min(x => x.Cost)));

            foreach (var x in results)
            {
                runs.Row(size, x.Variant, x.Roster, x.Seed, x.Cost, best[x.Roster], 100 * (x.Cost - best[x.Roster]), x.Ms);
            }

            foreach (var (name, _) in variants)
            {
                var mine = results.Where(x => x.Variant == name).ToList();
                var gaps = mine.Select(x => 100 * (x.Cost - best[x.Roster])).Order().ToList();
                var times = mine.Select(x => x.Ms).Order().ToList();
                var share = gaps.Count(g => g < 1e-7) / (double)gaps.Count;
                summary.Row(size, name, mine.Count, share, gaps.Average(), Percentile(gaps, 0.9), gaps.Max(), times.Average(), Percentile(times, 0.95));
                log.WriteLine($"  D7 {Versus(size)} {name}: en iyide %{100 * share:0}, ort. {gaps.Average():0.000} puan, p90 {Percentile(gaps, 0.9):0.000}, en kötü {gaps.Max():0.000}, {times.Average():0} ms (p95 {Percentile(times, 0.95):0})");
            }
        }

        Save(runs, "d7-runs.csv");
        Save(summary, "d7-summary.csv");
    }

    /// <summary>
    /// D8 (Dilim 27): havuz ataması. Bir ilin müsait oyuncuları × açık maçları büyüdükçe kesin çözüm (en düşük maliyetli akış) ne kadar
    /// sürer, açgözlü sıralama ne kadar kaybeder (toplam uyum, kalecisiz kalan maç)? Ürünün <see cref="PoolAssignment.ExactLimit"/>'i
    /// buradan. Küçük boyutlarda düğüm çoğaltmalı Macar'ın aynı oyuncuyu aynı maça kaç kez iki kez koyduğu da sayılır.
    /// Maç sayısı oyuncuların dörtte biri.
    /// </summary>
    private void D8()
    {
        int[] sizes = quick ? [20, 40] : [25, 50, 100, 200, 400, 500, 600, 700, 800, 1000, 1600, 3200];
        var seeds = quick ? 1 : 5;
        var runs = new Csv(
            "players", "matches", "seed", "edges", "largest_component_edges", "exact_ms", "greedy_ms", "exact_fit", "greedy_fit",
            "greedy_loss_pct", "keeperless", "keeperless_left_exact", "keeperless_left_greedy", "duplicated_hungarian_double_picks");
        var summary = new Csv(
            "players", "runs", "mean_edges", "mean_largest_component_edges", "mean_exact_ms", "p95_exact_ms", "max_exact_ms", "mean_greedy_ms",
            "mean_greedy_loss_pct", "max_greedy_loss_pct", "mean_keeperless_left_exact", "mean_keeperless_left_greedy");
        var warm = SyntheticPool.Create(1, 50, 12);
        PoolAssignment.Assign(warm.Matches, warm.Players, warm.Edges, int.MaxValue);
        foreach (var size in sizes)
        {
            var rows = new List<(int Edges, int Largest, double ExactMs, double GreedyMs, double Loss, int LeftExact, int LeftGreedy)>();
            for (var seed = 0; seed < seeds; seed++)
            {
                var pool = SyntheticPool.Create(8000 + (10 * size) + seed, size, Math.Max(1, size / 4));
                var (exact, exactMs) = Timed(() => PoolAssignment.Assign(pool.Matches, pool.Players, pool.Edges, int.MaxValue));
                var (greedy, greedyMs) = Timed(() => PoolAssignment.Assign(pool.Matches, pool.Players, pool.Edges, exactLimit: 0));
                var (exactFit, greedyFit) = (PoolAssignment.TotalFit(exact, pool.Edges), PoolAssignment.TotalFit(greedy, pool.Edges));
                if (greedyFit > exactFit)
                {
                    throw new InvalidOperationException("Greedy beat the exact assignment: the exact method is wrong.");
                }

                var loss = exactFit == 0 ? 0 : 100.0 * (exactFit - greedyFit) / exactFit;
                var largest = LargestComponent(pool.Edges);
                var doubles = size <= 200 ? DuplicatedHungarianDoublePicks(pool) : -1;
                var (leftExact, leftGreedy) = (KeeperlessLeft(pool, exact), KeeperlessLeft(pool, greedy));
                runs.Row(size, pool.Matches.Count, seed, pool.Edges.Count, largest, exactMs, greedyMs, exactFit, greedyFit, loss,
                    pool.KeeperlessMatches.Count, leftExact, leftGreedy, doubles);
                rows.Add((pool.Edges.Count, largest, exactMs, greedyMs, loss, leftExact, leftGreedy));
            }

            var times = rows.Select(r => r.ExactMs).Order().ToList();
            summary.Row(size, rows.Count, rows.Average(r => r.Edges), rows.Average(r => r.Largest), times.Average(), Percentile(times, 0.95), times.Max(),
                rows.Average(r => r.GreedyMs), rows.Average(r => r.Loss), rows.Max(r => r.Loss), rows.Average(r => r.LeftExact), rows.Average(r => r.LeftGreedy));
            log.WriteLine($"  D8 {size} oyuncu: {rows.Average(r => r.Edges):0} kenar (en büyük bileşen {rows.Average(r => r.Largest):0}), kesin {times.Average():0.0} ms (p95 {Percentile(times, 0.95):0.0}), açgözlü {rows.Average(r => r.GreedyMs):0.0} ms, açgözlü kaybı %{rows.Average(r => r.Loss):0.00} (en çok %{rows.Max(r => r.Loss):0.00}), kalecisiz kalan {rows.Average(r => r.LeftExact):0.0} / {rows.Average(r => r.LeftGreedy):0.0}");
        }

        Save(runs, "d8-runs.csv");
        Save(summary, "d8-summary.csv");
    }

    /// <summary>En büyük bağlantılı bileşenin kenar sayısı.</summary>
    internal static int LargestComponent(IReadOnlyList<PoolEdge> edges)
    {
        var parent = new Dictionary<Guid, Guid>();
        Guid Find(Guid x)
        {
            while (parent.TryGetValue(x, out var up) && up != x)
            {
                x = up;
            }

            return x;
        }

        foreach (var e in edges)
        {
            parent.TryAdd(e.PlayerId, e.PlayerId);
            parent.TryAdd(e.MatchId, e.MatchId);
            var (a, b) = (Find(e.PlayerId), Find(e.MatchId));
            if (a != b)
            {
                parent[a] = b;
            }
        }

        return edges.Count == 0 ? 0 : edges.GroupBy(e => Find(e.PlayerId)).Max(g => g.Count());
    }

    /// <summary>Kalecisi eksik olup "Önerilen"leri arasında kaleci olmayan maç sayısı.</summary>
    internal static int KeeperlessLeft(PoolInstance pool, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> assignment) =>
        pool.KeeperlessMatches.Count(m => !assignment.TryGetValue(m, out var set) || !set.Any(pool.Keepers.Contains));

    /// <summary>
    /// Düğüm çoğaltmalı Macar: oyuncu 2 kopya, maç eksiği kadar kopya, kare olsun diye sıfır maliyetli boş satır/sütun. Kaç oyuncunun
    /// iki kopyası aynı maça düştü (ürünün neden en düşük maliyetli akış kullandığının ölçümü)?
    /// </summary>
    internal static int DuplicatedHungarianDoublePicks(PoolInstance pool)
    {
        var rows = pool.Players.SelectMany(p => Enumerable.Repeat(p.Id, PoolAssignment.MaxRecommendationsPerPlayer)).ToList();
        var columns = pool.Matches.SelectMany(m => Enumerable.Repeat(m.Id, Math.Max(0, m.Missing))).ToList();
        var n = Math.Max(rows.Count, columns.Count);
        var fit = pool.Edges.ToDictionary(e => (e.PlayerId, e.MatchId), e => e.Fit);
        var cost = new double[n, n];
        for (var i = 0; i < rows.Count; i++)
        {
            for (var j = 0; j < columns.Count; j++)
            {
                cost[i, j] = -fit.GetValueOrDefault((rows[i], columns[j]));
            }
        }

        var (_, assignment) = Hungarian.Solve(cost);
        return Enumerable.Range(0, rows.Count)
            .Where(i => assignment[i] < columns.Count && fit.ContainsKey((rows[i], columns[assignment[i]])))
            .GroupBy(i => (rows[i], columns[assignment[i]]))
            .Count(g => g.Count() > 1);
    }

    /// <summary>"7'ye 7" (Türkçe ek, sayının okunuşuna göre).</summary>
    internal static string Versus(int size) => size switch
    {
        3 or 4 or 5 or 8 or 11 => $"{size}'e {size}",
        6 => $"{size}'ya {size}",
        7 => $"{size}'ye {size}",
        9 or 10 => $"{size}'a {size}",
        _ => $"{size}v{size}",
    };

    private static int ScoreOf(double cost) => (int)Math.Round(100 * (1 - cost), MidpointRounding.AwayFromZero);

    private static double Percent(double gap, double optimum) => optimum <= 1e-12 ? (gap <= 1e-12 ? 0 : double.PositiveInfinity) : 100 * gap / optimum;

    internal static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0)
        {
            return double.NaN;
        }

        var rank = p * (sorted.Count - 1);
        var low = (int)Math.Floor(rank);
        var high = (int)Math.Ceiling(rank);
        return sorted[low] + ((sorted[high] - sorted[low]) * (rank - low));
    }

    private static (T Result, double Ms) Timed<T>(Func<T> work)
    {
        var watch = Stopwatch.StartNew();
        var result = work();
        return (result, watch.Elapsed.TotalMilliseconds);
    }

    private static void WarmUp(BalanceProblem problem)
    {
        for (var i = 0; i < 3; i++)
        {
            GeneticTeamBalancer.Balance(problem, i, new GeneticOptions(Population: 20, Generations: 10));
        }
    }

    private void Save(Csv csv, string file) => csv.Save(Path.Combine(outputDirectory, file));
}
