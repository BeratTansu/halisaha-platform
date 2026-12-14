using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 27: havuzun kuralı (D4, D7, D10) ve toplu atama (D6): kapasiteler, en iyi toplam, eşitlik, bileşenler.</summary>
public sealed class PoolAssignmentTests
{
    private static readonly PoolPair Fits = new(
        TimeCovered: true, DistrictCovered: true, PositionFits: true, Blocked: false, Related: false, Busy: false,
        KnowsOrganizer: false, KnownOnly: false, PoolInvitedLast24Hours: false, RejectedPoolInvitationLast7Days: false);

    private static Guid Id(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    private static PoolMatch Match(int n, int missing = 5) => new(Id(1000 + n), missing);

    private static PoolPlayer Player(int n, int pending = 0) => new(Id(n), pending);

    private static PoolEdge Edge(int match, int player, int fit) => new(Id(1000 + match), Id(player), fit);

    private static List<(int Match, int Player)> Pairs(IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> result) =>
        [.. result.SelectMany(kv => kv.Value.Select(p => (Match: int.Parse(kv.Key.ToString()[^12..], System.Globalization.CultureInfo.InvariantCulture) - 1000,
            Player: int.Parse(p.ToString()[^12..], System.Globalization.CultureInfo.InvariantCulture)))).Order()];

    [Fact]
    public void IsEdge_WhenEverythingFits()
    {
        Assert.True(PoolRules.IsEdge(Fits));
    }

    public static TheoryData<string, PoolPair> Breaks => new()
    {
        { "başka gün ya da dilim", Fits with { TimeCovered = false } },
        { "başka ilçe", Fits with { DistrictCovered = false } },
        { "pozisyon açık değil", Fits with { PositionFits = false } },
        { "engel", Fits with { Blocked = true } },
        { "maçla zaten ilişkisi var", Fits with { Related = true } },
        { "o dilimde başka maçı var", Fits with { Busy = true } },
        { "yalnızca tanıdıklarım, tanımıyor", Fits with { KnownOnly = true } },
        { "24 saatte bir davet", Fits with { PoolInvitedLast24Hours = true } },
        { "7 gün ret", Fits with { RejectedPoolInvitationLast7Days = true } },
        { "engel tanıdığa da", Fits with { Blocked = true, KnowsOrganizer = true } },
        { "meşgul tanıdığa da", Fits with { Busy = true, KnowsOrganizer = true } },
    };

    [Theory]
    [MemberData(nameof(Breaks))]
    public void IsEdge_IsFalse_WhenOneRuleBreaks(string why, PoolPair pair) =>
        Assert.False(PoolRules.IsEdge(pair), why);

    [Fact]
    public void KnownOnly_IsVisibleToAnOrganizerHeKnows()
    {
        Assert.True(PoolRules.IsEdge(Fits with { KnownOnly = true, KnowsOrganizer = true }));
    }

    [Fact]
    public void TheInvitationLimits_DoNotApplyToAnOrganizerHeKnows()
    {
        // D7: arkadaş ve birlikte oynadıklar sınırın dışında.
        Assert.True(PoolRules.IsEdge(Fits with { KnowsOrganizer = true, PoolInvitedLast24Hours = true, RejectedPoolInvitationLast7Days = true }));
    }

    [Fact]
    public void APlayer_IsRecommendedInHisTwoBestMatchesAtMost()
    {
        // Ahmet (1) kaleci; Mert'in (1), Emre'nin (2) ve Can'ın (3) maçı kalecisiz.
        var result = PoolAssignment.Assign([Match(1), Match(2), Match(3)], [Player(1)], [Edge(1, 1, 70), Edge(2, 1, 90), Edge(3, 1, 80)]);

        Assert.Equal([(2, 1), (3, 1)], Pairs(result));
    }

    [Fact]
    public void AMatch_GetsAtMostItsMissingCount()
    {
        var result = PoolAssignment.Assign(
            [Match(1, missing: 1), Match(2)], [Player(1), Player(2)], [Edge(1, 1, 90), Edge(1, 2, 80), Edge(2, 2, 40)]);

        Assert.Equal([(1, 1), (2, 2)], Pairs(result));
    }

    [Fact]
    public void AFullMatchOrAPlayerWithoutEdges_GetsNothing()
    {
        var result = PoolAssignment.Assign([Match(1, missing: 0), Match(2)], [Player(1), Player(2)], [Edge(1, 1, 90)]);

        Assert.Empty(result);
    }

    [Fact]
    public void ThePairIsCountedOnce_EvenIfTheMatchMissesMany()
    {
        // Düğüm çoğaltmalı Macar'ın tuzağı: Ahmet'in iki kopyası aynı maçın iki yerine düşmez.
        var result = PoolAssignment.Assign([Match(1, missing: 5)], [Player(1)], [Edge(1, 1, 90), Edge(1, 1, 90)]);

        Assert.Equal([(1, 1)], Pairs(result));
    }

    [Fact]
    public void TheBestTotal_BeatsTakingTheBestPairFirst()
    {
        // Açgözlü: Ahmet–X (100) ve Ahmet–Y (99) alır, Mert'e yer kalmaz: 199. En iyisi Ahmet Y ve Z'de, Mert X'te: 294.
        PoolEdge[] edges = [Edge(1, 1, 100), Edge(2, 1, 99), Edge(3, 1, 98), Edge(1, 2, 97)];
        PoolMatch[] matches = [Match(1, 1), Match(2, 1), Match(3, 1)];
        PoolPlayer[] players = [Player(1), Player(2)];

        var exact = PoolAssignment.Assign(matches, players, edges);
        var greedy = PoolAssignment.Assign(matches, players, edges, exactLimit: 0);

        Assert.Equal([(1, 2), (2, 1), (3, 1)], Pairs(exact));
        Assert.Equal(294, PoolAssignment.TotalFit(exact, edges));
        Assert.Equal(199, PoolAssignment.TotalFit(greedy, edges));
    }

    [Fact]
    public void OnATie_TheOneWithFewerPendingInvitationsWins_ThenTheSmallerId()
    {
        var fewer = PoolAssignment.Assign([Match(1, 1)], [Player(1, pending: 2), Player(2, pending: 0)], [Edge(1, 1, 80), Edge(1, 2, 80)]);
        var byId = PoolAssignment.Assign([Match(1, 1)], [Player(2), Player(1)], [Edge(1, 2, 80), Edge(1, 1, 80)]);

        Assert.Equal([(1, 2)], Pairs(fewer));
        Assert.Equal([(1, 1)], Pairs(byId));
    }

    [Fact]
    public void TheResult_DoesNotDependOnTheInputOrder()
    {
        var random = new Random(27);
        var (matches, players, edges) = RandomProblem(random, 6, 8, 20);

        var first = PoolAssignment.Assign(matches, players, edges);
        var shuffled = PoolAssignment.Assign(
            [.. matches.OrderBy(_ => random.Next())], [.. players.OrderBy(_ => random.Next())], [.. edges.OrderBy(_ => random.Next())]);

        Assert.Equal(Pairs(first), Pairs(shuffled));
    }

    [Fact]
    public void EachComponent_IsSolvedOnItsOwn_AndOnlyTheBigOneGoesGreedy()
    {
        // Küçük bileşen (4 kenar): yukarıdaki tuzak, eşikte. Büyük bileşen (5 kenar, başka oyuncu ve maçlar) eşiği aşar.
        PoolEdge[] small = [Edge(1, 1, 100), Edge(2, 1, 99), Edge(3, 1, 98), Edge(1, 2, 97)];
        PoolEdge[] big = [Edge(11, 11, 100), Edge(12, 11, 99), Edge(13, 11, 98), Edge(11, 12, 97), Edge(13, 12, 10)];
        PoolMatch[] matches = [Match(1, 1), Match(2, 1), Match(3, 1), Match(11, 1), Match(12, 1), Match(13, 1)];
        PoolPlayer[] players = [Player(1), Player(2), Player(11), Player(12)];
        PoolEdge[] all = [.. small, .. big];

        var result = PoolAssignment.Assign(matches, players, all, exactLimit: 4);

        // Küçük: kesin (Ahmet Y ve Z'de, Mert X'te). Büyük: açgözlü (11–X 100, 11–Y 99; 12'ye yalnızca Z kaldı).
        Assert.Equal([(1, 2), (2, 1), (3, 1), (11, 11), (12, 11), (13, 12)], Pairs(result));
    }

    [Fact]
    public void Exact_MatchesBruteForce_OnSmallRandomProblems()
    {
        var random = new Random(4);
        for (var round = 0; round < 300; round++)
        {
            var (matches, players, edges) = RandomProblem(random, 1 + random.Next(4), 1 + random.Next(4), random.Next(10));

            var result = PoolAssignment.Assign(matches, players, edges);

            Assert.Equal(BruteForce(matches, edges), PoolAssignment.TotalFit(result, edges));
            Assert.All(players, p => Assert.True(result.Values.Count(s => s.Contains(p.Id)) <= PoolAssignment.MaxRecommendationsPerPlayer));
            Assert.All(matches, m => Assert.True((result.GetValueOrDefault(m.Id)?.Count ?? 0) <= m.Missing));
            Assert.All(result, kv => Assert.All(kv.Value, p => Assert.Contains(edges, e => e.MatchId == kv.Key && e.PlayerId == p)));
        }
    }

    [Fact]
    public void Greedy_NeverBreaksACapacity()
    {
        var random = new Random(8);
        for (var round = 0; round < 100; round++)
        {
            var (matches, players, edges) = RandomProblem(random, 5, 6, 25);

            var result = PoolAssignment.Assign(matches, players, edges, exactLimit: 0);

            Assert.All(players, p => Assert.True(result.Values.Count(s => s.Contains(p.Id)) <= PoolAssignment.MaxRecommendationsPerPlayer));
            Assert.All(matches, m => Assert.True((result.GetValueOrDefault(m.Id)?.Count ?? 0) <= m.Missing));
            Assert.True(PoolAssignment.TotalFit(result, edges) <= PoolAssignment.TotalFit(PoolAssignment.Assign(matches, players, edges), edges));
        }
    }

    private static (PoolMatch[] Matches, PoolPlayer[] Players, PoolEdge[] Edges) RandomProblem(Random random, int matchCount, int playerCount, int edgeCount)
    {
        var matches = Enumerable.Range(1, matchCount).Select(i => Match(i, random.Next(3))).ToArray();
        var players = Enumerable.Range(1, playerCount).Select(i => Player(i, random.Next(3))).ToArray();
        var edges = Enumerable.Range(0, edgeCount)
            .Select(_ => Edge(1 + random.Next(matchCount), 1 + random.Next(playerCount), 25 + (random.Next(5) * 10)))
            .DistinctBy(e => (e.MatchId, e.PlayerId))
            .ToArray();
        return (matches, players, edges);
    }

    /// <summary>Kenarların her alt kümesi: kapasiteleri tutan en büyük toplam.</summary>
    private static int BruteForce(PoolMatch[] matches, PoolEdge[] edges)
    {
        var best = 0;
        for (var mask = 0; mask < 1 << edges.Length; mask++)
        {
            var chosen = edges.Where((_, i) => (mask & (1 << i)) != 0).ToList();
            if (chosen.GroupBy(e => e.PlayerId).All(g => g.Count() <= PoolAssignment.MaxRecommendationsPerPlayer)
                && matches.All(m => chosen.Count(e => e.MatchId == m.Id) <= m.Missing))
            {
                best = Math.Max(best, chosen.Sum(e => e.Fit));
            }
        }

        return best;
    }
}
