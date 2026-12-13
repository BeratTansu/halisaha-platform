using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Bir oyuncunun takım dengelemedeki gücü (Dilim 18, karar 18-1). Saklanmaz, her istekte hesaplanır. Oyuncunun kendi yazdığı
/// seviye bir tahmindir ("bildirenin çıkarı varsa bildirim veri değildir"); aldığı puanlar kanıttır. İkisi puan sayısına göre
/// karışır: hiç puanı yoksa yalnızca seviye, puanı çoğaldıkça ortalama öne geçer.
/// <c>güç = (n · puanOrtalaması + k · seviye) / (n + k)</c>, k = <see cref="PriorWeight"/>.
/// </summary>
public static class PlayerStrength
{
    /// <summary>Seviyenin kaç puan yerine geçtiği: üç puandan sonra kanıt tahmini geçer.</summary>
    public const int PriorWeight = 3;

    public static double Of(int skillLevel, double? ratingAverage, int ratingCount)
    {
        if (skillLevel is < MatchRules.MinSkillLevel or > MatchRules.MaxSkillLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(skillLevel), skillLevel, "Skill level is out of range.");
        }

        if (ratingCount <= 0 || ratingAverage is not { } average)
        {
            return skillLevel;
        }

        return ((ratingCount * average) + (PriorWeight * skillLevel)) / (ratingCount + PriorWeight);
    }
}

/// <summary>
/// Dengelemeye giren biri: kadro oyuncusu ya da +1 (<paramref name="IsGuest"/>). <paramref name="Position"/> yalnızca +1'de boş
/// olabilir. <paramref name="CurrentTeam"/>: şu anki sahadaki takımı (eşit iki bölünmeden az kişiyi yerinden oynatanı seçmek ve
/// "kaç kişi takım değiştiriyor" demek için). <paramref name="FixedTeam"/>: algoritmanın dokunmadığı takım (seviyesi verilmemiş,
/// organizatörün yerleştirdiği +1, karar 18-3).
/// </summary>
public sealed record BalanceCandidate(Guid Id, bool IsGuest, Position? Position, double Strength, Team? CurrentTeam = null, Team? FixedTeam = null);

/// <summary>
/// Dengelemenin sonucu: herkesin takımı ve açıklama için takım düzeyindeki sayılar (karar 18-6: oyuncu başına güç yok).
/// </summary>
public sealed record TeamBalance(
    IReadOnlyDictionary<Guid, Team> Teams, double StrengthA, double StrengthB, int GoalkeepersA, int GoalkeepersB, int Moved)
{
    /// <summary>İki takımın gücü arasındaki fark, güçlü takımın yüzdesi olarak, tam sayıya yuvarlanmış.</summary>
    public int DifferencePercent => PercentOf(StrengthA, StrengthB);

    /// <summary>İki gücün farkı, güçlü olanın yüzdesi olarak, tam sayıya yuvarlanmış (Dilim 25'te önizleme de kullanır).</summary>
    public static int PercentOf(double strengthA, double strengthB)
    {
        var stronger = Math.Max(strengthA, strengthB);
        return stronger <= 0 ? 0 : (int)Math.Round(Math.Abs(strengthA - strengthB) / stronger * 100, MidpointRounding.AwayFromZero);
    }
}

/// <summary>
/// Takım dengeleme (Dilim 18, karar 18-7): kadroyu iki takıma, maliyeti en düşük olacak biçimde böler. Bu bir bölme (partition)
/// problemi; genel hâli NP-zor. Halısahada bir maçta en fazla 2 × <see cref="MatchRules.MaxTeamSize"/> kişi var, bu yüzden bütün
/// bölünmeler denenir (tam arama) ve kesin en iyisi bulunur: 11'e 11'de takımın büyüklüğü sabitken C(22, 11) = 705 432 bölünme.
/// <para>
/// Maliyet: güç farkı + kaleci farkı × <see cref="GoalkeeperWeight"/> + hat (defans, orta saha, forvet) farkları ×
/// <see cref="LineWeight"/>. Kaleci ağırlığı bir oyuncunun en yüksek gücünden büyük: kaleciler eşit paylaştırılabiliyorsa her
/// zaman paylaştırılır. Eşit maliyette şu anki takımından en az kişiyi oynatan, o da eşitse ilk bulunan: aynı kadro her zaman aynı
/// sonucu verir (deterministik).
/// </para>
/// <para>
/// Takımların büyüklüğü olabildiğince eşit (fark en fazla bir); <see cref="BalanceCandidate.FixedTeam"/>'i olan takımında kalır.
/// </para>
/// <para>
/// Dilim 25'ten beri önizleme <see cref="GeneticTeamBalancer"/>'ı kullanır; bu tam arama deneylerde karşılaştırma tabanı olarak
/// kalır (yalnızca güçle bölme, yer ve diziliş yok).
/// </para>
/// </summary>
public static class TeamBalancer
{
    public const double GoalkeeperWeight = 10;

    public const double LineWeight = 0.5;

    /// <summary>Tam aramanın sınırı: en fazla bu kadar kişi taşınabilir (2 × 11; bit maskesi 32 bitte kalır).</summary>
    public const int MaxMovable = 2 * MatchRules.MaxTeamSize;

    private const double Epsilon = 1e-9;

    public static TeamBalance Balance(int teamSize, IReadOnlyList<BalanceCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentOutOfRangeException.ThrowIfLessThan(teamSize, 1);

        if (candidates.Select(c => c.Id).Distinct().Count() != candidates.Count)
        {
            throw new ArgumentException("Every candidate must appear once.", nameof(candidates));
        }

        var total = candidates.Count;
        if (total > 2 * teamSize)
        {
            throw new ArgumentException("More candidates than the two teams can hold.", nameof(candidates));
        }

        var fixedA = candidates.Where(c => c.FixedTeam == Team.A).ToList();
        var fixedB = candidates.Where(c => c.FixedTeam == Team.B).ToList();
        var movable = candidates.Where(c => c.FixedTeam is null).ToList();
        if (movable.Count > MaxMovable)
        {
            throw new ArgumentException($"At most {MaxMovable} movable candidates.", nameof(candidates));
        }

        var sizes = SizesOfA(teamSize, total, fixedA.Count, fixedB.Count);
        var best = Search(movable, Tally.Of(fixedA), Tally.Of(fixedB), sizes.Select(size => size - fixedA.Count));

        var teams = new Dictionary<Guid, Team>();
        fixedA.ForEach(c => teams[c.Id] = Team.A);
        fixedB.ForEach(c => teams[c.Id] = Team.B);
        for (var i = 0; i < movable.Count; i++)
        {
            teams[movable[i].Id] = (best.Mask & (1L << i)) != 0 ? Team.A : Team.B;
        }

        var finalA = Tally.Of(candidates.Where(c => teams[c.Id] == Team.A));
        var finalB = Tally.Of(candidates.Where(c => teams[c.Id] == Team.B));
        return new TeamBalance(teams, finalA.Strength, finalB.Strength, finalA.Goalkeepers, finalB.Goalkeepers, best.Moved);
    }

    /// <summary>
    /// Tam arama. Her bölünme bir bit maskesi (1 = A takımı); bir bölünmede A'nın toplamı biliniyorsa B'ninki "hepsi eksi A"dır,
    /// bu yüzden yalnızca A toplanır. Diziler ve tam sayılar: 11'e 11'de 705 432 bölünme tek istekte biter.
    /// </summary>
    private static (long Mask, double Cost, int Moved) Search(
        IReadOnlyList<BalanceCandidate> movable, Tally fixedA, Tally fixedB, IEnumerable<int> movableSizesOfA)
    {
        var n = movable.Count;
        var strength = new double[n];
        var line = new int[n]; // 0 bilinmiyor, 1 kaleci … 4 forvet
        var current = new int[n]; // 0 yok, 1 A, 2 B
        var all = new int[5];
        var allStrength = fixedB.Strength;
        for (var i = 0; i < n; i++)
        {
            strength[i] = movable[i].Strength;
            line[i] = movable[i].Position is { } p ? (int)p : 0;
            current[i] = movable[i].CurrentTeam is { } t ? (int)t : 0;
            all[line[i]]++;
            allStrength += strength[i];
        }

        // B = sabit B + (taşınanların hepsi − A'ya giden taşınanlar).
        int[] fixedALines = [0, fixedA.Goalkeepers, fixedA.Defenders, fixedA.Midfielders, fixedA.Forwards];
        int[] fixedBLines = [0, fixedB.Goalkeepers, fixedB.Defenders, fixedB.Midfielders, fixedB.Forwards];
        var inA = new int[5];
        var withCurrent = current.Count(c => c != 0);
        var everyone = (1L << n) - 1;

        var best = (Mask: -1L, Cost: double.MaxValue, Moved: int.MaxValue);
        void Consider(long mask, double cost, int moved)
        {
            if (cost < best.Cost - Epsilon || (Math.Abs(cost - best.Cost) <= Epsilon && moved < best.Moved))
            {
                best = (mask, cost, moved);
            }
        }

        foreach (var k in movableSizesOfA)
        {
            if (k < 0 || k > n)
            {
                continue;
            }

            // Simetri: sabit kimse yokken ve takımlar eşitken bir bölünme ile tersi (A ↔ B) aynı maliyettedir. Yalnızca son kişinin
            // B'de olduğu yarı aranır, her bölünmenin tersi de aynı anda değerlendirilir: iş yarıya iner.
            var symmetric = fixedA.Count == 0 && fixedB.Count == 0 && 2 * k == n && n > 0;

            // n kişiden k kişilik bütün alt kümeler, küçükten büyüğe bit maskesi (Gosper'ın yöntemi).
            var limit = symmetric ? 1L << (n - 1) : 1L << n;
            for (var mask = (1L << k) - 1; mask < limit; mask = NextSubset(mask, k))
            {
                var sumA = fixedA.Strength;
                var moved = 0;
                Array.Clear(inA);
                for (var i = 0; i < n; i++)
                {
                    var isA = (mask >> i & 1) != 0;
                    if (isA)
                    {
                        sumA += strength[i];
                        inA[line[i]]++;
                    }

                    if (current[i] != 0 && current[i] != (isA ? 1 : 2))
                    {
                        moved++;
                    }
                }

                var sumB = allStrength - (sumA - fixedA.Strength);
                var cost = Math.Abs(sumA - sumB);
                for (var l = 1; l <= 4; l++)
                {
                    var a = fixedALines[l] + inA[l];
                    var b = fixedBLines[l] + all[l] - inA[l];
                    cost += (l == 1 ? GoalkeeperWeight : LineWeight) * Math.Abs(a - b);
                }

                Consider(mask, cost, moved);
                if (symmetric)
                {
                    Consider(~mask & everyone, cost, withCurrent - moved);
                }
            }
        }

        return best;
    }

    /// <summary>A takımının olabilecek büyüklükleri: iki takım da sığar, sabitler yerinde kalır; aralarında farkı en küçük olanlar.</summary>
    private static List<int> SizesOfA(int teamSize, int total, int fixedA, int fixedB)
    {
        var low = Math.Max(fixedA, total - teamSize);
        var high = Math.Min(teamSize, total - fixedB);
        if (low > high)
        {
            throw new ArgumentException("The fixed candidates do not fit the teams.");
        }

        var sizes = Enumerable.Range(low, high - low + 1).ToList();
        var closest = sizes.Min(size => Math.Abs((2 * size) - total));
        return [.. sizes.Where(size => Math.Abs((2 * size) - total) == closest)];
    }

    /// <summary>Aynı sayıda biti olan bir sonraki maske; k = 0'da tek alt küme (boş) vardır, döngü biter.</summary>
    private static long NextSubset(long mask, int k)
    {
        if (k == 0)
        {
            return long.MaxValue;
        }

        var lowest = mask & -mask;
        var ripple = mask + lowest;
        return (((ripple ^ mask) >> 2) / lowest) | ripple;
    }

    private readonly record struct Tally(double Strength, int Goalkeepers, int Defenders, int Midfielders, int Forwards, int Count = 0)
    {
        public Tally Add(BalanceCandidate candidate) => new(
            Strength + candidate.Strength,
            Goalkeepers + (candidate.Position == Position.Goalkeeper ? 1 : 0),
            Defenders + (candidate.Position == Position.Defender ? 1 : 0),
            Midfielders + (candidate.Position == Position.Midfielder ? 1 : 0),
            Forwards + (candidate.Position == Position.Forward ? 1 : 0),
            Count + 1);

        public static Tally Of(IEnumerable<BalanceCandidate> candidates) => candidates.Aggregate(default(Tally), (tally, c) => tally.Add(c));
    }
}
