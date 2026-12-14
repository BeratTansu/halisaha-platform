namespace Halisaha.Domain.Rules;

/// <summary>Havuzdaki bir oyuncu (Dilim 27): kaç bekleyen daveti var (eşitlikte azı önce).</summary>
public sealed record PoolPlayer(Guid Id, int PendingInvitations);

/// <summary>Bir ildeki açık maç: kaç kişi eksik (en çok o kadar "Önerilen").</summary>
public sealed record PoolMatch(Guid Id, int Missing);

/// <summary>Oyuncu bu maça önerilebilir (<see cref="PoolRules.IsEdge"/>), uyumu <paramref name="Fit"/> (<see cref="MatchFit"/>).</summary>
public sealed record PoolEdge(Guid MatchId, Guid PlayerId, int Fit);

/// <summary>
/// Bir oyuncu–maç çiftinin havuz soruları (Dilim 27). Hepsi sorgudan gelir, hiçbiri saklanmaz: meşgul (D10) ve davet sınırı (D7)
/// kadrodan ve isteklerden o an hesaplanır.
/// </summary>
/// <param name="TimeCovered">Müsaitliği maçın gününü ve dilimini kapsıyor, süresi dolmamış.</param>
/// <param name="DistrictCovered">Maçın ilçesi seçtiği ilçelerden.</param>
/// <param name="PositionFits">Seçtiği pozisyonlardan biri maçta açık (ya da "Fark etmez", ya da maçın hat açığı yok).</param>
/// <param name="Blocked">İkisinden biri ötekini engellemiş (iki yön).</param>
/// <param name="Related">Bu maçla zaten bir ilişkisi var: organizatör, kadroda, bekleyen isteği ya da reddettiği daveti var.</param>
/// <param name="Busy">O gün o dilimde kadrosunda iptal edilmemiş başka bir maç var (D10).</param>
/// <param name="KnowsOrganizer">Organizatörle arkadaş ya da birlikte oynamışlar.</param>
/// <param name="KnownOnly">"Yalnızca tanıdıklarım görsün" (D4).</param>
/// <param name="PoolInvitedLast24Hours">Bu organizatörün maçlarından son 24 saatte havuz daveti almış (D7).</param>
/// <param name="RejectedPoolInvitationLast7Days">Bu organizatörün bir havuz davetini son 7 günde reddetmiş (D7).</param>
public sealed record PoolPair(
    bool TimeCovered,
    bool DistrictCovered,
    bool PositionFits,
    bool Blocked,
    bool Related,
    bool Busy,
    bool KnowsOrganizer,
    bool KnownOnly,
    bool PoolInvitedLast24Hours,
    bool RejectedPoolInvitationLast7Days);

/// <summary>Havuzun kuralları (Dilim 27, D4–D7, D10).</summary>
public static class PoolRules
{
    /// <summary>Bir organizatör bir müsait oyuncuya bu kadar sürede en çok bir havuz daveti gönderir (D7).</summary>
    public static readonly TimeSpan InvitationWindow = TimeSpan.FromHours(24);

    /// <summary>Havuz davetini reddeden, o organizatörün havuzunda bu kadar süre görünmez (D7).</summary>
    public static readonly TimeSpan RejectionCooldown = TimeSpan.FromDays(7);

    /// <summary>
    /// Oyuncu bu maçın havuzunda görünür mü? Zaman, yer ve pozisyon tutmalı; engel, ilişki ve meşguliyet yok; "yalnızca tanıdıklarım"
    /// dediyse organizatör tanıdık olmalı; D7 sınırları yalnızca tanımayan organizatöre (arkadaş ve birlikte oynadıklar dışarıda).
    /// </summary>
    public static bool IsEdge(PoolPair pair)
    {
        ArgumentNullException.ThrowIfNull(pair);
        return pair.TimeCovered
               && pair.DistrictCovered
               && pair.PositionFits
               && !pair.Blocked
               && !pair.Related
               && !pair.Busy
               && (!pair.KnownOnly || pair.KnowsOrganizer)
               && (pair.KnowsOrganizer || (!pair.PoolInvitedLast24Hours && !pair.RejectedPoolInvitationLast7Days));
    }
}

/// <summary>
/// Toplu atama (Dilim 27, D6): ildeki açık maçlar × müsait oyuncular, toplam uyumu en yüksek "Önerilen" eşleşmesi. Her oyuncu en
/// çok <see cref="MaxRecommendationsPerPlayer"/> maçta, her maç en çok eksiği kadar oyuncuyla; bir oyuncu bir maçta bir kez.
/// <para>
/// Kesin çözüm en düşük maliyetli akış: kaynak → oyuncu (kapasite 2) → maç (kapasite 1, maliyet −uyum) → hedef (kapasite eksik).
/// Kısa yollar Dijkstra ve potansiyellerle (Macar algoritmasının aynı fikri; Macar bunun kapasiteleri 1 olan hâli). Düğüm çoğaltmalı
/// Macar burada yanlış olurdu: oyuncunun iki kopyası aynı maçın iki yerine düşebilir. Yol maliyeti artık negatif değilse durur:
/// toplam uyum en yüksek (en çok sayıda eşleşme değil).
/// </para>
/// <para>
/// Problem bağlantılı bileşenlere bölünür (ortak oyuncusu olmayan maç grupları birbirini etkilemez). Kenarı <see cref="ExactLimit"/>'i
/// aşan bileşen, yalnızca o bileşende, açgözlü çözülür: kenarlar uyum sırasıyla, kapasite izin verdikçe. Saf fonksiyon; her istekte
/// hesaplanır, saklanmaz. Eşitlikte bekleyen daveti az olan, sonra Id: aynı girdi hep aynı sonucu verir.
/// </para>
/// </summary>
public static class PoolAssignment
{
    public const int MaxRecommendationsPerPlayer = 2;

    /// <summary>
    /// Kesin çözülen en büyük bileşen (kenar sayısı). D8 deneyinde ölçüldü (2 çekirdekli bulut makinesi, Release): ~750 kenarlık bileşen
    /// ~33 ms, ~1 130–1 290 kenar 70–85 ms; istek başına 50 ms bütçeyle sınır 900. Açgözlü aynı boyutta ~3 ms ve toplam uyumdan %3–4
    /// kaybediyor (<c>experiments/results/d8-*.csv</c>).
    /// </summary>
    public const int ExactLimit = 900;

    /// <summary>Önerilenler: maç → oyuncular.</summary>
    public static IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> Assign(
        IReadOnlyList<PoolMatch> matches, IReadOnlyList<PoolPlayer> players, IReadOnlyList<PoolEdge> edges) =>
        Assign(matches, players, edges, ExactLimit);

    /// <param name="exactLimit">Deney ve testler için: kesin çözülecek en büyük bileşen.</param>
    public static IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> Assign(
        IReadOnlyList<PoolMatch> matches, IReadOnlyList<PoolPlayer> players, IReadOnlyList<PoolEdge> edges, int exactLimit)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(edges);

        var problem = Problem.Build(matches, players, edges);
        var chosen = new List<int>();
        foreach (var component in problem.Components())
        {
            chosen.AddRange(component.Count > exactLimit ? problem.Greedy(component) : problem.Exact(component));
        }

        return chosen
            .GroupBy(e => problem.Edges[e].MatchId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<Guid>)g.Select(e => problem.Edges[e].PlayerId).ToHashSet());
    }

    /// <summary>Bir eşleşmenin toplam uyumu (deney ve testler için).</summary>
    public static int TotalFit(IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> assignment, IReadOnlyList<PoolEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        ArgumentNullException.ThrowIfNull(edges);
        return edges.Where(e => assignment.TryGetValue(e.MatchId, out var set) && set.Contains(e.PlayerId)).Sum(e => e.Fit);
    }

    /// <summary>Sıkıştırılmış problem: oyuncu ve maçlar 0'dan numaralı, kenarlar geçerli ve tekil.</summary>
    private sealed class Problem
    {
        public required List<PoolEdge> Edges { get; init; }
        public required int[] EdgePlayer { get; init; }
        public required int[] EdgeMatch { get; init; }
        public required int[] MatchCapacity { get; init; }
        public required int[] PlayerPending { get; init; }
        public required int PlayerCount { get; init; }

        public static Problem Build(IReadOnlyList<PoolMatch> matches, IReadOnlyList<PoolPlayer> players, IReadOnlyList<PoolEdge> edges)
        {
            // Sıra Id'ye göre: sonuç girdinin sırasından bağımsız.
            var playerIndex = players.DistinctBy(p => p.Id).OrderBy(p => p.Id).Select((p, i) => (p, i)).ToDictionary(x => x.p.Id, x => x.i);
            var matchIndex = matches.DistinctBy(m => m.Id).OrderBy(m => m.Id).Select((m, i) => (m, i)).ToDictionary(x => x.m.Id, x => x.i);
            var pending = new int[playerIndex.Count];
            foreach (var p in players.DistinctBy(p => p.Id))
            {
                pending[playerIndex[p.Id]] = Math.Max(0, p.PendingInvitations);
            }

            var capacity = new int[matchIndex.Count];
            foreach (var m in matches.DistinctBy(m => m.Id))
            {
                capacity[matchIndex[m.Id]] = Math.Max(0, m.Missing);
            }

            // Bilinmeyen uçlu, eksiği olmayan maça giden ve tekrarlanan kenar atılır (ilki kalır).
            var kept = edges
                .Where(e => playerIndex.ContainsKey(e.PlayerId) && matchIndex.TryGetValue(e.MatchId, out var m) && capacity[m] > 0)
                .DistinctBy(e => (e.MatchId, e.PlayerId))
                .OrderBy(e => e.MatchId).ThenBy(e => e.PlayerId)
                .ToList();

            return new Problem
            {
                Edges = kept,
                EdgePlayer = [.. kept.Select(e => playerIndex[e.PlayerId])],
                EdgeMatch = [.. kept.Select(e => matchIndex[e.MatchId])],
                MatchCapacity = capacity,
                PlayerPending = pending,
                PlayerCount = playerIndex.Count,
            };
        }

        /// <summary>Bağlantılı bileşenler (union-find); her biri kenar numaralarının listesi.</summary>
        public IEnumerable<List<int>> Components()
        {
            var parent = Enumerable.Range(0, PlayerCount + MatchCapacity.Length).ToArray();
            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }

                return x;
            }

            for (var e = 0; e < Edges.Count; e++)
            {
                var (a, b) = (Find(EdgePlayer[e]), Find(PlayerCount + EdgeMatch[e]));
                if (a != b)
                {
                    parent[Math.Max(a, b)] = Math.Min(a, b);
                }
            }

            return Enumerable.Range(0, Edges.Count).GroupBy(e => Find(EdgePlayer[e])).OrderBy(g => g.Key).Select(g => g.ToList());
        }

        /// <summary>
        /// Kenarın maliyeti, tek sayıda: önce uyum (büyük olan ucuz), sonra bekleyen davet (az olan ucuz), sonra oyuncunun sırası.
        /// Eşitlik bozucular uyumun bir birimini asla geçmez.
        /// </summary>
        private long Cost(int e) => (-(long)Edges[e].Fit << 40) + ((long)Math.Min(PlayerPending[EdgePlayer[e]], 0xFFFFF) << 20) + EdgePlayer[e];

        public IEnumerable<int> Greedy(List<int> component)
        {
            var playerUsed = new Dictionary<int, int>();
            var matchUsed = new Dictionary<int, int>();
            foreach (var e in component.OrderBy(Cost).ThenBy(e => EdgeMatch[e]))
            {
                var (p, m) = (EdgePlayer[e], EdgeMatch[e]);
                if (playerUsed.GetValueOrDefault(p) < MaxRecommendationsPerPlayer && matchUsed.GetValueOrDefault(m) < MatchCapacity[m])
                {
                    playerUsed[p] = playerUsed.GetValueOrDefault(p) + 1;
                    matchUsed[m] = matchUsed.GetValueOrDefault(m) + 1;
                    yield return e;
                }
            }
        }

        /// <summary>En düşük maliyetli akış (ardışık kısa yollar, Dijkstra + potansiyel).</summary>
        public IEnumerable<int> Exact(List<int> component)
        {
            // Yerel numaralar: 0 kaynak, 1..P oyuncular, P+1..P+M maçlar, son hedef.
            var players = component.Select(e => EdgePlayer[e]).Distinct().Order().ToList();
            var matches = component.Select(e => EdgeMatch[e]).Distinct().Order().ToList();
            var pLocal = players.Select((p, i) => (p, i)).ToDictionary(x => x.p, x => 1 + x.i);
            var mLocal = matches.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => 1 + players.Count + x.i);
            var sink = 1 + players.Count + matches.Count;
            var graph = new Graph(sink + 1);

            foreach (var p in players)
            {
                graph.Add(0, pLocal[p], MaxRecommendationsPerPlayer, 0);
            }

            var edgeArc = new Dictionary<int, int>();
            foreach (var e in component)
            {
                edgeArc[e] = graph.Add(pLocal[EdgePlayer[e]], mLocal[EdgeMatch[e]], 1, Cost(e));
            }

            foreach (var m in matches)
            {
                graph.Add(mLocal[m], sink, MatchCapacity[m], 0);
            }

            graph.MinCostFlow(0, sink);
            return component.Where(e => graph.Flow(edgeArc[e]) > 0);
        }
    }

    /// <summary>Artık ağ; yay ve ters yayı ardışık (i, i^1).</summary>
    private sealed class Graph(int nodes)
    {
        private readonly List<int> _to = [];
        private readonly List<int> _capacity = [];
        private readonly List<long> _cost = [];
        private readonly List<int>[] _out = [.. Enumerable.Range(0, nodes).Select(_ => new List<int>())];

        public int Add(int from, int to, int capacity, long cost)
        {
            var arc = _to.Count;
            _to.Add(to);
            _capacity.Add(capacity);
            _cost.Add(cost);
            _out[from].Add(arc);
            _to.Add(from);
            _capacity.Add(0);
            _cost.Add(-cost);
            _out[to].Add(arc + 1);
            return arc;
        }

        public int Flow(int arc) => _capacity[arc ^ 1];

        public void MinCostFlow(int source, int sink)
        {
            var n = _out.Length;
            // Başlangıç potansiyeli: ağ başta katmanlı ve döngüsüz (kaynak → oyuncu → maç → hedef), negatif maliyet yalnızca oyuncu → maç
            // yaylarında; Bellman–Ford düğüm sırasıyla tek geçişte doğru sonucu verir.
            var potential = new long[n];
            Array.Fill(potential, long.MaxValue / 4);
            potential[source] = 0;
            for (var u = 0; u < n; u++)
            {
                foreach (var arc in _out[u])
                {
                    if (_capacity[arc] > 0 && potential[u] + _cost[arc] < potential[_to[arc]])
                    {
                        potential[_to[arc]] = potential[u] + _cost[arc];
                    }
                }
            }

            var distance = new long[n];
            var previous = new int[n];
            while (true)
            {
                Array.Fill(distance, long.MaxValue);
                Array.Fill(previous, -1);
                distance[source] = 0;
                var queue = new PriorityQueue<int, long>();
                queue.Enqueue(source, 0);
                while (queue.TryDequeue(out var u, out var d))
                {
                    if (d != distance[u])
                    {
                        continue;
                    }

                    foreach (var arc in _out[u])
                    {
                        var v = _to[arc];
                        if (_capacity[arc] == 0)
                        {
                            continue;
                        }

                        var reduced = d + _cost[arc] + potential[u] - potential[v];
                        if (reduced < distance[v])
                        {
                            distance[v] = reduced;
                            previous[v] = arc;
                            queue.Enqueue(v, reduced);
                        }
                    }
                }

                if (distance[sink] == long.MaxValue)
                {
                    return;
                }

                // Gerçek yol maliyeti = indirgenmiş + potansiyel farkı. Negatif değilse toplam uyum artmaz: dur.
                if (distance[sink] + potential[sink] - potential[source] >= 0)
                {
                    return;
                }

                // Ulaşılamayan ya da hedeften uzak düğüm hedefin uzaklığı kadar artar: indirgenmiş maliyetler negatif olmaz.
                for (var v = 0; v < n; v++)
                {
                    potential[v] += Math.Min(distance[v], distance[sink]);
                }

                // Her yol bir birim taşır: kaynak → oyuncu → maç → … → hedef yolunun darboğazı en az 1.
                for (var v = sink; v != source; v = _to[previous[v] ^ 1])
                {
                    _capacity[previous[v]] -= 1;
                    _capacity[previous[v] ^ 1] += 1;
                }
            }
        }
    }
}
