using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Experiments;

/// <summary>Sentetik bir il (Dilim 27, D8): müsait oyuncular, açık maçlar ve aralarındaki havuz kenarları.</summary>
public sealed record PoolInstance(
    IReadOnlyList<PoolMatch> Matches,
    IReadOnlyList<PoolPlayer> Players,
    IReadOnlyList<PoolEdge> Edges,
    IReadOnlySet<Guid> KeeperlessMatches,
    IReadOnlySet<Guid> Keepers);

/// <summary>
/// Sentetik il üreticisi (D8). Gerçek veri yok; dağılımlar uzman tahmini: 30 ilçe (komşuluk Id farkı 1–2), oyuncu 1–3 gün, akşam
/// ağırlıklı dilim, en çok 3 ilçe, pozisyon %15 kaleci / %30 defans / %30 orta / %15 forvet / %10 fark etmez; maçların %40'ı kalecisiz,
/// 1–8 eksik. Kenar ürünün kuralıyla (gün + dilim + ilçe + açık hat) ve ağırlığı ürünün <see cref="MatchFit"/>'iyle. Tohumlu.
/// </summary>
public static class SyntheticPool
{
    private const int Districts = 30;

    public static PoolInstance Create(int seed, int playerCount, int matchCount)
    {
        var random = new Random(seed);
        // Tohumlu Id'ler: eşitlik bozucu (Id) da tekrarlanabilir olsun.
        Guid NextId()
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            return new Guid(bytes);
        }

        var players = Enumerable.Range(0, playerCount).Select(_ => NewPlayer(random, NextId())).ToList();
        var matches = Enumerable.Range(0, matchCount).Select(_ => NewMatch(random, NextId())).ToList();

        var edges = new List<PoolEdge>();
        foreach (var m in matches)
        {
            var open = m.Gaps.Open;
            foreach (var p in players)
            {
                if ((p.Days & (1 << m.Day)) == 0 || (p.Slots & m.Slot) == 0 || !p.Districts.Contains(m.District))
                {
                    continue;
                }

                IReadOnlyList<Position> lines = p.Positions == PositionSet.Any ? [p.Line] : AvailabilityWindow.LinesOf(p.Positions);
                if (p.Positions != PositionSet.Any && open.Count > 0 && !lines.Any(open.Contains))
                {
                    continue;
                }

                var fit = MatchFit.Score(
                    new FitPlayer(p.Districts[0], 34, lines, p.Strength, []),
                    new FitMatch(m.District, 34, DaySlot.Evening, m.Missing, m.Gaps, m.Average, KnownPlayers: 0),
                    available: true);
                edges.Add(new PoolEdge(m.Id, p.Id, fit.Points));
            }
        }

        return new PoolInstance(
            [.. matches.Select(m => new PoolMatch(m.Id, m.Missing))],
            [.. players.Select(p => new PoolPlayer(p.Id, random.Next(3)))],
            edges,
            matches.Where(m => m.Gaps.Goalkeepers > 0).Select(m => m.Id).ToHashSet(),
            players.Where(p => (p.Positions & PositionSet.Goalkeeper) != 0).Select(p => p.Id).ToHashSet());
    }

    private sealed record Player(Guid Id, int Days, AvailabilitySlots Slots, List<int> Districts, PositionSet Positions, Position Line, double Strength);

    private sealed record Game(Guid Id, int Day, AvailabilitySlots Slot, int District, int Missing, LineGaps Gaps, double Average);

    private static Player NewPlayer(Random random, Guid id)
    {
        var days = 0;
        for (var i = 1 + random.Next(3); i > 0; i--)
        {
            days |= 1 << random.Next(7);
        }

        var slots = random.NextDouble() switch
        {
            < 0.10 => AvailabilitySlots.Any,
            < 0.25 => AvailabilitySlots.Day,
            < 0.75 => AvailabilitySlots.Evening,
            _ => AvailabilitySlots.Night,
        };
        var home = random.Next(Districts);
        var districts = new List<int> { home };
        for (var extra = random.Next(3); extra > 0; extra--)
        {
            var neighbour = Math.Clamp(home + random.Next(-2, 3), 0, Districts - 1);
            if (!districts.Contains(neighbour))
            {
                districts.Add(neighbour);
            }
        }

        var positions = random.NextDouble() switch
        {
            < 0.15 => PositionSet.Goalkeeper,
            < 0.45 => PositionSet.Defender,
            < 0.75 => PositionSet.Midfielder,
            < 0.90 => PositionSet.Forward,
            _ => PositionSet.Any,
        };
        var line = positions == PositionSet.Any ? (Position)(1 + random.Next(4)) : AvailabilityWindow.LinesOf(positions)[0];
        return new Player(id, days, slots, districts, positions, line, Math.Clamp(3 + (random.NextDouble() * 2) - 1, 1, 5));
    }

    private static Game NewMatch(Random random, Guid id)
    {
        var slot = random.NextDouble() switch
        {
            < 0.15 => AvailabilitySlots.Day,
            < 0.75 => AvailabilitySlots.Evening,
            _ => AvailabilitySlots.Night,
        };
        var missing = 1 + random.Next(8);
        var keeperless = random.NextDouble() < 0.4;
        // Karma 7'ye 7 (14 yer): varsayılan diziliş iki takım 3-2-1. Kadroya giren 14 − eksik kişi, kaleler (doluysa) önce.
        var present = 14 - missing;
        var roster = new List<Position>();
        if (!keeperless)
        {
            roster.AddRange([Position.Goalkeeper, Position.Goalkeeper]);
        }

        Position[] outfield = [Position.Defender, Position.Defender, Position.Defender, Position.Midfielder, Position.Midfielder, Position.Forward];
        while (roster.Count < present)
        {
            roster.Add(outfield[random.Next(outfield.Length)]);
        }

        var gaps = LineGaps.Of(MatchType.Mixed, 14, null, null, roster.Take(present));
        return new Game(id, random.Next(7), slot, random.Next(Districts), missing, gaps, Math.Clamp(3 + (random.NextDouble() * 2) - 1, 1, 5));
    }
}
