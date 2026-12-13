using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Genetik algoritmanın ayarları (Dilim 24'teki tasarım). Varsayılanlar literatürdeki yaygın değerler; Dilim 25 deneyleri
/// (D1–D6) bunları karşılaştırır. Turnuva 2'li: 3'lü turnuva küçük problemlerde erken yakınsadı (tam aramayla karşılaştırmada
/// 90 denemenin 17'sinde en iyiyi kaçırdı, 2'li hiçbirinde). <paramref name="LocalSearch"/>: en iyi çözümü sonunda yer değiştirmelerle cilalar (memetik).
/// <paramref name="Starts"/>: kaç bağımsız başlangıç; en iyisi alınır. Tek koşu sık sık erken yakınsıyor (D1: 5'e 5'te gerçek en
/// iyiyi koşuların %53,5'inde buldu); aynı süreyi daha büyük popülasyona ya da daha çok nesle vermek az kazandırıyor (D7). Dört
/// başlangıç 5'e 5'te %92,5'e çıktı, 7'ye 7'de bilinen en iyiye ortalama farkı 1,3 puandan 0,6 puana indirdi; 11'e 11 yine
/// saniyenin dörtte biri civarında (bulut, 2 çekirdek).
/// Durma ölçütü saat değil nesil sayısı: aynı kadro her makinede aynı sonucu verir.
/// </summary>
public sealed record GeneticOptions(
    int Population = 100,
    int Generations = 200,
    double CrossoverRate = 0.9,
    double MutationRate = 0.2,
    int Elites = 2,
    int TournamentSize = 2,
    bool LocalSearch = true,
    int Starts = 4)
{
    public static GeneticOptions Default { get; } = new();

    /// <summary>
    /// Yalnızca deneyler (Dilim 25 Parti 2): ölçütlerin başka ağırlıkları (ağırlık duyarlılığı; hat eşleşmesi kapalı). Boşsa
    /// <see cref="BalanceCriteria.Weights"/>.
    /// </summary>
    internal IReadOnlyList<double>? Weights { get; init; }

    /// <summary>
    /// Yalnızca deneyler (D5): sert kuralları onarmak yerine cezalandırmak. Kuralı bozan çözüm aynen kalır, maliyetine onarımın
    /// gerektirdiği her yer değişimi için <see cref="GeneticTeamBalancer.PenaltyPerSwap"/> eklenir; sonuç en sonda onarılır.
    /// </summary>
    internal bool Penalty { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(Population, 2, nameof(Population));
        ArgumentOutOfRangeException.ThrowIfNegative(Generations, nameof(Generations));
        ArgumentOutOfRangeException.ThrowIfNegative(Elites, nameof(Elites));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(Elites, Population, nameof(Elites));
        ArgumentOutOfRangeException.ThrowIfLessThan(TournamentSize, 1, nameof(TournamentSize));
        ArgumentOutOfRangeException.ThrowIfLessThan(Starts, 1, nameof(Starts));
        if (CrossoverRate is < 0 or > 1 || MutationRate is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(CrossoverRate), "Rates are between 0 and 1.");
        }
    }
}

/// <summary>
/// Dengelemenin sonucu: diziliş ve yerler, puan, şu anki takımından kaç kişinin değiştiği ve deneyler için her neslin en iyi
/// maliyeti (yakınsama eğrisi; birden çok başlangıçta kazanan başlangıcınki).
/// </summary>
public sealed record BalanceResult(BalanceArrangement Arrangement, BalanceScore Score, int Moved, IReadOnlyList<double> BestCostByGeneration);

/// <summary>
/// Takım dengeleme, genetik algoritmayla (Dilim 25, karar 31). Dilim 18'in tam araması yalnızca takımları bölüyordu; artık
/// bölme, iki takımın dizilişi ve herkesin yeri birlikte aranıyor. Hat eşleşmesi iki takımın yerleşimini birbirine bağladığı
/// için problem ayrı ayrı çözülemez ve arama uzayı 11'e 11'de 10^21'i aşar (Dilim 24 dokümanı).
/// <list type="bullet">
/// <item>Kromozom: A'nın dizilişi, B'nin dizilişi ve 2 × takım büyüklüğü yerin permütasyonu (ilk yarısı A). Oyuncu sayısından
/// büyük değerler boş yerdir; böylece sıralı çaprazlama (OX) boş yerleri de taşır.</item>
/// <item>Onarım (sert kurallar): sabit takımlı +1 kendi takımında; en az iki kaleci varsa her takımda bir; takımların kişi sayısı
/// en fazla bir farklı; takımda kaleci varsa kalede o durur.</item>
/// <item>Seçim: k'lı turnuva. Çaprazlama: OX, dizilişler takım takım ebeveynlerden. Mutasyon: iki yeri değiştir, üç yeri döndür ya
/// da bir takımın dizilişini değiştir. Seçkincilik: en iyi birkaç çözüm aynen geçer.</item>
/// </list>
/// Rastgelelik tohumlu: aynı problem ve tohum her zaman aynı sonucu verir (önizleme maç kimliğinden tohum alır). Birden çok
/// başlangıçta her başlangıcın tohumu bundan türetilir (<see cref="StartSeed"/>); ilki tohumun kendisi.
/// </summary>
public static class GeneticTeamBalancer
{
    private const double FormationMutationShare = 0.3;
    private const double RotationMutationShare = 0.2;
    private const double Epsilon = 1e-12;

    /// <summary>Ceza modunda (deney) bozuk kural başına eklenen maliyet: en kötü geçerli çözümün maliyeti (1) kadar.</summary>
    internal const double PenaltyPerSwap = 1;

    /// <summary>Maç kimliğinden tohum: aynı maçta "Takımları dengele" her basışta aynı öneriyi verir.</summary>
    public static int SeedOf(Guid id)
    {
        var bytes = id.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }

    public static BalanceResult Balance(BalanceProblem problem, int seed, GeneticOptions? options = null)
    {
        options ??= GeneticOptions.Default;
        options.Validate();
        var compiled = CompiledProblem.Of(problem, options.Weights);
        Individual? best = null;
        IReadOnlyList<double> history = [];
        for (var start = 0; start < options.Starts; start++)
        {
            var candidate = new Search(compiled, options, new Random(StartSeed(seed, start))).Run(out var candidateHistory);
            if (best is null || candidate.Cost < best.Cost - Epsilon)
            {
                best = candidate; // eşitlikte önceki başlangıç kalır
                history = candidateHistory;
            }
        }

        var arrangement = compiled.Decode(best!.FormationA, best.FormationB, best.Slots);
        return new BalanceResult(arrangement, compiled.Score(best.FormationA, best.FormationB, best.Slots), Moved(problem, arrangement), history);
    }

    /// <summary>Bir başlangıcın tohumu: ilki verilen tohum, sonrakiler ondan büyük bir asal adımla (taşma bilerek serbest).</summary>
    internal static int StartSeed(int seed, int start) => unchecked(seed + (start * 1_000_003));

    /// <summary>
    /// Sert kuralları sağlar, gerekirse yer değiştirerek. Bir şey değiştiyse <c>true</c>: değişmediyse çözüm zaten geçerliydi
    /// (testlerdeki tam arama geçerli çözümleri böyle süzer).
    /// </summary>
    internal static bool Repair(CompiledProblem problem, int[] slots) => RepairCount(problem, slots) > 0;

    /// <summary>Onarım, kaç yer değişimi gerektiğiyle (ceza modunda bozukluğun ölçüsü). 0: çözüm zaten geçerliydi.</summary>
    internal static int RepairCount(CompiledProblem problem, int[] slots)
    {
        var swaps = 0;
        var n = problem.TeamSize;

        int TeamOf(int slot) => slot < n ? 1 : 2;
        int Start(int team) => team == 1 ? 0 : n;
        bool Free(int value) => problem.IsEmpty(value) || problem.Fixed[value] == 0;
        int KeepersIn(int team)
        {
            var count = 0;
            for (var s = Start(team); s < Start(team) + n; s++)
            {
                count += !problem.IsEmpty(slots[s]) && problem.IsKeeper[slots[s]] ? 1 : 0;
            }

            return count;
        }

        void Swap(int i, int j)
        {
            (slots[i], slots[j]) = (slots[j], slots[i]);
            swaps++;
        }

        // 1. Sabit takımı olan kendi takımına: o takımda boş ya da serbest bir yerle değişir (sondan, kale en son).
        for (var s = 0; s < 2 * n; s++)
        {
            var p = slots[s];
            if (problem.IsEmpty(p) || problem.Fixed[p] == 0 || problem.Fixed[p] == TeamOf(s))
            {
                continue;
            }

            var target = problem.Fixed[p];
            for (var t = Start(target) + n - 1; t >= Start(target); t--)
            {
                if (Free(slots[t]))
                {
                    Swap(s, t);
                    break;
                }
            }
        }

        // 2. En az iki kaleci varsa her takımda bir.
        var keepers = 0;
        for (var p = 0; p < problem.PlayerCount; p++)
        {
            keepers += problem.IsKeeper[p] ? 1 : 0;
        }

        if (keepers >= 2)
        {
            foreach (var (empty, full) in new[] { (1, 2), (2, 1) })
            {
                if (KeepersIn(empty) > 0)
                {
                    continue;
                }

                var from = -1;
                for (var s = Start(full) + n - 1; s >= Start(full); s--)
                {
                    if (!problem.IsEmpty(slots[s]) && problem.IsKeeper[slots[s]] && problem.Fixed[slots[s]] == 0)
                    {
                        from = s; // sondan: kaledeki kaleci yerinde kalsın
                        break;
                    }
                }

                for (var t = Start(empty) + n - 1; from >= 0 && t >= Start(empty); t--)
                {
                    if (Free(slots[t]))
                    {
                        Swap(from, t);
                        break;
                    }
                }
            }
        }

        // 3. Kişi sayıları en fazla bir farklı: kalabalık takımdan serbest biri diğerinin boş yerine.
        while (true)
        {
            int countA = 0, countB = 0;
            for (var s = 0; s < 2 * n; s++)
            {
                if (!problem.IsEmpty(slots[s]))
                {
                    _ = s < n ? countA++ : countB++;
                }
            }

            if (Math.Abs(countA - countB) <= 1)
            {
                break;
            }

            var big = countA > countB ? 1 : 2;
            var small = 3 - big;
            var keepLastKeeper = keepers >= 2 && KeepersIn(big) <= 1;
            var from = -1;
            for (var s = Start(big) + n - 1; s >= Start(big); s--)
            {
                var p = slots[s];
                if (!problem.IsEmpty(p) && problem.Fixed[p] == 0 && !(keepLastKeeper && problem.IsKeeper[p]))
                {
                    from = s;
                    break;
                }
            }

            var to = -1;
            for (var t = Start(small) + n - 1; t >= Start(small); t--)
            {
                if (problem.IsEmpty(slots[t]))
                {
                    to = t;
                    break;
                }
            }

            if (from < 0 || to < 0)
            {
                break; // sabitler yüzünden eşitlenemiyor
            }

            Swap(from, to);
        }

        // 4. Takımda kaleci varsa kalede kaleci.
        foreach (var team in new[] { 1, 2 })
        {
            var goal = Start(team);
            if (!problem.IsEmpty(slots[goal]) && problem.IsKeeper[slots[goal]])
            {
                continue;
            }

            for (var s = goal + 1; s < goal + n; s++)
            {
                if (!problem.IsEmpty(slots[s]) && problem.IsKeeper[slots[s]])
                {
                    Swap(goal, s);
                    break;
                }
            }
        }

        return swaps;
    }

    /// <summary>Ceza modunun maliyeti: çözüm değiştirilmeden puanlanır, onarımın gerektirdiği her değişim için ceza eklenir.</summary>
    internal static double PenalizedCost(CompiledProblem problem, int formationA, int formationB, int[] slots) =>
        problem.Cost(formationA, formationB, slots) + (RepairCount(problem, (int[])slots.Clone()) * PenaltyPerSwap);

    private static int Moved(BalanceProblem problem, BalanceArrangement arrangement) =>
        problem.Players.Count(p => p.CurrentTeam is { } current && arrangement.TeamOf(p.Id) != current);

    private sealed class Individual(int formationA, int formationB, int[] slots)
    {
        public int FormationA { get; set; } = formationA;

        public int FormationB { get; set; } = formationB;

        public int[] Slots { get; } = slots;

        public double Cost { get; set; }

        public Individual Copy() => new(FormationA, FormationB, (int[])Slots.Clone()) { Cost = Cost };
    }

    private sealed class Search(CompiledProblem problem, GeneticOptions options, Random random)
    {
        private int SlotCount => problem.SlotCount;

        public Individual Run(out IReadOnlyList<double> history)
        {
            var population = Enumerable.Range(0, options.Population).Select(_ => Evaluate(RandomIndividual())).ToList();
            var bests = new List<double>(options.Generations + 1);
            for (var generation = 0; generation < options.Generations; generation++)
            {
                population = [.. population.OrderBy(i => i.Cost)]; // kararlı sıralama: eşitlikte sıra korunur
                bests.Add(population[0].Cost);
                var next = population.Take(options.Elites).Select(i => i.Copy()).ToList();
                while (next.Count < options.Population)
                {
                    var first = Tournament(population);
                    var second = Tournament(population);
                    var child = random.NextDouble() < options.CrossoverRate ? Crossover(first, second) : first.Copy();
                    if (random.NextDouble() < options.MutationRate)
                    {
                        Mutate(child);
                    }

                    next.Add(Evaluate(child));
                }

                population = next;
            }

            var best = population.OrderBy(i => i.Cost).First();
            if (options.Penalty)
            {
                Repair(problem, best.Slots); // ceza modunda en iyi bozuk kalmış olabilir: sonuç her zaman geçerli
                best.Cost = problem.Cost(best.FormationA, best.FormationB, best.Slots);
            }

            if (options.LocalSearch)
            {
                Polish(best);
            }

            bests.Add(best.Cost);
            history = bests;
            return best;
        }

        private Individual Evaluate(Individual individual)
        {
            if (options.Penalty)
            {
                individual.Cost = PenalizedCost(problem, individual.FormationA, individual.FormationB, individual.Slots);
                return individual;
            }

            Repair(problem, individual.Slots);
            individual.Cost = problem.Cost(individual.FormationA, individual.FormationB, individual.Slots);
            return individual;
        }

        private Individual RandomIndividual()
        {
            var slots = Enumerable.Range(0, SlotCount).ToArray();
            random.Shuffle(slots);
            return new Individual(random.Next(problem.FormationsA.Count), random.Next(problem.FormationsB.Count), slots);
        }

        private Individual Tournament(List<Individual> population)
        {
            var best = population[random.Next(population.Count)];
            for (var i = 1; i < options.TournamentSize; i++)
            {
                var other = population[random.Next(population.Count)];
                if (other.Cost < best.Cost)
                {
                    best = other;
                }
            }

            return best;
        }

        /// <summary>Sıralı çaprazlama (OX): birinci ebeveynden bir parça aynen, kalanı ikincinin sırasıyla.</summary>
        private Individual Crossover(Individual first, Individual second)
        {
            var start = random.Next(SlotCount);
            var end = random.Next(start, SlotCount);
            var child = new int[SlotCount];
            var taken = new bool[SlotCount];
            for (var i = start; i <= end; i++)
            {
                child[i] = first.Slots[i];
                taken[child[i]] = true;
            }

            var write = (end + 1) % SlotCount;
            for (var k = 0; k < SlotCount; k++)
            {
                var value = second.Slots[(end + 1 + k) % SlotCount];
                if (taken[value])
                {
                    continue;
                }

                child[write] = value;
                taken[value] = true;
                write = (write + 1) % SlotCount;
            }

            var formationA = random.Next(2) == 0 ? first.FormationA : second.FormationA;
            var formationB = random.Next(2) == 0 ? first.FormationB : second.FormationB;
            return new Individual(formationA, formationB, child);
        }

        private void Mutate(Individual individual)
        {
            var canChangeFormation = problem.FormationsA.Count > 1 || problem.FormationsB.Count > 1;
            if (canChangeFormation && random.NextDouble() < FormationMutationShare)
            {
                if (problem.FormationsA.Count > 1 && (problem.FormationsB.Count == 1 || random.Next(2) == 0))
                {
                    individual.FormationA = Another(individual.FormationA, problem.FormationsA.Count);
                }
                else
                {
                    individual.FormationB = Another(individual.FormationB, problem.FormationsB.Count);
                }

                return;
            }

            var i = random.Next(SlotCount);
            var j = random.Next(SlotCount - 1);
            j = j >= i ? j + 1 : j;
            if (SlotCount >= 3 && random.NextDouble() < RotationMutationShare / (1 - FormationMutationShare))
            {
                int k;
                do
                {
                    k = random.Next(SlotCount);
                }
                while (k == i || k == j);

                Rotate(individual.Slots, i, j, k);
                return;
            }

            (individual.Slots[i], individual.Slots[j]) = (individual.Slots[j], individual.Slots[i]);
        }

        private int Another(int current, int count)
        {
            var next = random.Next(count - 1);
            return next >= current ? next + 1 : next;
        }

        /// <summary>
        /// Yerel arama (memetik cila). Önce yer hamleleri: iki yeri değiştirmek ya da üç yeri döndürmek (A→B→C→A; iki değişimle
        /// bulunamayan "üçlü kaydırma"). Sonra her takım için öbür dizilişler: diziliş değişince oyuncular da yeniden yerleşir,
        /// sonuç daha iyiyse alınır. Hiçbir hamle maliyeti düşürmeyene kadar. Sert kuralı bozan hamle yok sayılır.
        /// </summary>
        private void Polish(Individual best)
        {
            var improved = true;
            while (improved)
            {
                Descend(best);
                improved = false;
                for (var team = 0; team < 2; team++)
                {
                    var count = team == 0 ? problem.FormationsA.Count : problem.FormationsB.Count;
                    var current = team == 0 ? best.FormationA : best.FormationB;
                    for (var f = 0; f < count; f++)
                    {
                        if (f == current)
                        {
                            continue;
                        }

                        var candidate = best.Copy();
                        SetFormation(candidate, team, f);
                        candidate.Cost = problem.Cost(candidate.FormationA, candidate.FormationB, candidate.Slots);
                        Descend(candidate);
                        if (candidate.Cost < best.Cost - Epsilon)
                        {
                            Array.Copy(candidate.Slots, best.Slots, SlotCount);
                            best.FormationA = candidate.FormationA;
                            best.FormationB = candidate.FormationB;
                            best.Cost = candidate.Cost;
                            improved = true;
                            break;
                        }
                    }

                    if (improved)
                    {
                        break;
                    }
                }
            }
        }

        /// <summary>Yer hamleleriyle iniş: önce değişimler, takılınca üçlü döndürmeler.</summary>
        private void Descend(Individual best)
        {
            var slots = best.Slots;
            var improved = true;
            while (improved)
            {
                improved = false;
                for (var i = 0; i < SlotCount; i++)
                {
                    for (var j = i + 1; j < SlotCount; j++)
                    {
                        if (problem.IsEmpty(slots[i]) && problem.IsEmpty(slots[j]))
                        {
                            continue;
                        }

                        (slots[i], slots[j]) = (slots[j], slots[i]);
                        if (TryAccept(best))
                        {
                            improved = true;
                        }
                        else
                        {
                            (slots[i], slots[j]) = (slots[j], slots[i]);
                        }
                    }
                }

                if (improved)
                {
                    continue;
                }

                for (var i = 0; i < SlotCount && !improved; i++)
                {
                    for (var j = 0; j < SlotCount && !improved; j++)
                    {
                        for (var k = 0; k < SlotCount && !improved; k++)
                        {
                            if (i == j || j == k || i == k || i > j || i > k)
                            {
                                continue; // i en küçüğü: her döndürme bir kez (i→j→k ve i→k→j ayrı)
                            }

                            Rotate(slots, i, j, k);
                            if (TryAccept(best))
                            {
                                improved = true;
                            }
                            else
                            {
                                Rotate(slots, i, k, j); // geri
                            }
                        }
                    }
                }
            }
        }

        /// <summary>i'deki j'ye, j'deki k'ya, k'daki i'ye.</summary>
        private static void Rotate(int[] slots, int i, int j, int k) =>
            (slots[j], slots[k], slots[i]) = (slots[i], slots[j], slots[k]);

        private static void SetFormation(Individual individual, int team, int formation)
        {
            if (team == 0)
            {
                individual.FormationA = formation;
            }
            else
            {
                individual.FormationB = formation;
            }
        }

        private bool TryAccept(Individual candidate)
        {
            if (Repair(problem, (int[])candidate.Slots.Clone()))
            {
                return false;
            }

            var cost = problem.Cost(candidate.FormationA, candidate.FormationB, candidate.Slots);
            if (cost >= candidate.Cost - Epsilon)
            {
                return false;
            }

            candidate.Cost = cost;
            return true;
        }
    }
}
