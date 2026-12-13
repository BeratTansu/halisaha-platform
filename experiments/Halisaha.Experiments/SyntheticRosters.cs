using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Experiments;

/// <summary>
/// Bir sentetik kadronun tarifi: takım büyüklüğü (kalecisiyle), kişi sayısı, kaç kaleci ve kaç seviyesi verilmemiş +1 (organizatörün
/// bir takıma koyduğu, karar 18-3).
/// </summary>
public sealed record RosterSpec(int TeamSize, int Players, int Keepers = 2, int FixedGuests = 0)
{
    public static RosterSpec Full(int teamSize, int keepers = 2) => new(teamSize, 2 * teamSize, keepers);
}

/// <summary>
/// Sentetik kadrolar (karar 30-1: henüz gerçek veri yok). Aynı tohum her makinede aynı kadroyu verir. Dağılımlar uzman tahmini,
/// ölçülmüş değil; deneylerin sonucu bu varsayımlara bağlıdır ve raporda böyle yazılır.
/// <list type="bullet">
/// <item>Seviye: ortalama 3, standart sapma 1 olan normal dağılımdan, 1–5'e yuvarlanır. Maçlarda alınan puan sayısı 0–8, puan
/// ortalaması seviye ± 0,5. Güç ürünün kuralıyla (<see cref="PlayerStrength"/>).</item>
/// <item>Pozisyon: ilk <see cref="RosterSpec.Keepers"/> kişi kaleci; diğerleri %35 defans, %35 orta saha, %30 forvet. %40'ının
/// komşu hatta ikinci pozisyonu var.</item>
/// <item>Taraf: %40 fark etmez, %35 sağ, %20 sol, %5 orta.</item>
/// <item>Özellikler: güç + pozisyonun profili (forvet şutta, defans defansta güçlü…) + gürültü (sapma 0,6), 1–5.</item>
/// <item>Geçmiş: %60'ı son maçlarda kendi hattında oynamış. Oyuncuların ~%70'i 2–4 kişilik arkadaş gruplarında; grup içi çiftler son
/// 5 maçın 2–5'inde aynı takımda. Ayrıca rastgele çiftler bir kez.</item>
/// <item>+1: pozisyonsuz, gücü ve özellikleri üyelerin ortalaması, sırayla A ve B'ye sabit (ürünün +1 kuralı).</item>
/// </list>
/// </summary>
public static class SyntheticRosters
{
    private static readonly Position[] Field = [Position.Defender, Position.Midfielder, Position.Forward];

    // Özellik sırası: hız, şut, pas, teknik, defans.
    private static readonly Dictionary<Position, double[]> Profiles = new()
    {
        [Position.Goalkeeper] = [-0.5, -0.8, 0, -0.3, 0.3],
        [Position.Defender] = [0, -0.6, 0, -0.2, 0.8],
        [Position.Midfielder] = [0, 0, 0.6, 0.4, -0.2],
        [Position.Forward] = [0.3, 0.7, 0, 0.2, -0.8],
    };

    public static BalanceProblem Create(int seed, RosterSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        if (spec.Players > 2 * spec.TeamSize || spec.Keepers + spec.FixedGuests > spec.Players || spec.Keepers < 0 || spec.FixedGuests < 0)
        {
            throw new ArgumentException("The roster does not fit.", nameof(spec));
        }

        var random = new Random(seed);
        var members = new List<BalancePlayer>();
        var memberCount = spec.Players - spec.FixedGuests;
        for (var i = 0; i < memberCount; i++)
        {
            members.Add(Member(random, keeper: i < spec.Keepers));
        }

        var average = members.Count == 0 ? 3 : members.Average(m => m.Strength);
        var guests = Enumerable.Range(0, spec.FixedGuests).Select(i => new BalancePlayer(
            NextGuid(random), IsGuest: true, Primary: null, Secondary: null, PlayingSide.Any, average,
            BalanceAttributes.Uniform(average), [], CurrentTeam: i % 2 == 0 ? Team.A : Team.B, FixedTeam: i % 2 == 0 ? Team.A : Team.B));

        return new BalanceProblem(spec.TeamSize, [.. members, .. guests], Teammates(random, members));
    }

    private static BalancePlayer Member(Random random, bool keeper)
    {
        var level = (int)Math.Clamp(Math.Round(Normal(random, 3, 1)), 1, 5);
        var ratings = random.Next(0, 9);
        var average = Math.Clamp(level + Normal(random, 0, 0.5), 1, 5);
        var strength = PlayerStrength.Of(level, ratings == 0 ? null : average, ratings);

        var primary = keeper ? Position.Goalkeeper : Pick(random, (Field[0], 0.35), (Field[1], 0.35), (Field[2], 0.30));
        Position? secondary = !keeper && random.NextDouble() < 0.4 ? Adjacent(random, primary) : null;
        var side = keeper ? PlayingSide.Any
            : Pick(random, (PlayingSide.Any, 0.40), (PlayingSide.Right, 0.35), (PlayingSide.Left, 0.20), (PlayingSide.Center, 0.05));

        var profile = Profiles[primary];
        var values = profile.Select(offset => Math.Round(Math.Clamp(strength + offset + Normal(random, 0, 0.6), 1, 5), 1)).ToArray();
        var attributes = new BalanceAttributes(values[0], values[1], values[2], values[3], values[4]);

        PlayedSpot[] spots = random.NextDouble() < 0.6
            ? [new PlayedSpot(primary, keeper ? PlayingSide.Center
                : side == PlayingSide.Any ? Pick(random, (PlayingSide.Left, 1.0 / 3), (PlayingSide.Center, 1.0 / 3), (PlayingSide.Right, 1.0 / 3)) : side)]
            : [];

        return new BalancePlayer(NextGuid(random), IsGuest: false, primary, secondary, side, strength, attributes, spots,
            CurrentTeam: random.Next(2) == 0 ? Team.A : Team.B);
    }

    private static List<RecentTeammates> Teammates(Random random, List<BalancePlayer> members)
    {
        var counts = new Dictionary<(int, int), int>();
        var order = Enumerable.Range(0, members.Count).ToArray();
        random.Shuffle(order);
        var at = 0;
        while (at < order.Length)
        {
            var size = 2 + random.Next(3);
            var group = order.Skip(at).Take(size).ToArray();
            at += size;
            if (group.Length < 2 || random.NextDouble() >= 0.7)
            {
                continue;
            }

            for (var i = 0; i < group.Length; i++)
            {
                for (var j = i + 1; j < group.Length; j++)
                {
                    counts[Pair(group[i], group[j])] = random.Next(2, 6);
                }
            }
        }

        for (var k = 0; k < members.Count / 2; k++)
        {
            var a = random.Next(members.Count);
            var b = random.Next(members.Count);
            if (a != b)
            {
                counts.TryAdd(Pair(a, b), 1);
            }
        }

        return [.. counts.OrderBy(c => c.Key).Select(c => new RecentTeammates(members[c.Key.Item1].Id, members[c.Key.Item2].Id, c.Value))];
    }

    private static (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);

    private static Position Adjacent(Random random, Position primary) => primary switch
    {
        Position.Defender => Position.Midfielder,
        Position.Forward => Position.Midfielder,
        _ => random.Next(2) == 0 ? Position.Defender : Position.Forward,
    };

    private static T Pick<T>(Random random, params (T Value, double Weight)[] options)
    {
        var roll = random.NextDouble() * options.Sum(o => o.Weight);
        foreach (var (value, weight) in options)
        {
            if (roll < weight)
            {
                return value;
            }

            roll -= weight;
        }

        return options[^1].Value;
    }

    /// <summary>Box–Muller: tohumlu <see cref="Random"/>'dan normal dağılım.</summary>
    internal static double Normal(Random random, double mean, double deviation)
    {
        var u1 = 1 - random.NextDouble();
        var u2 = random.NextDouble();
        return mean + (deviation * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
    }

    private static Guid NextGuid(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }
}
