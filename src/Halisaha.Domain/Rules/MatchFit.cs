using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Bir öneri gerekçesi (Dilim 20, karar 20-5). Puanı eşit iki gerekçeden <see cref="MatchFit.TieOrder"/>'da önce gelen önce
/// gösterilir. Sayı olarak istemciye gitmez (adıyla gider), yine de yalnızca sona eklenir. Dilim 27: hat açığı (kaleci sinyali
/// dört hatta genişledi) ve müsaitlik.
/// </summary>
public enum FitReason
{
    GoalkeeperNeeded = 1,
    SimilarLevel = 2,
    SameDistrict = 3,
    KnowsSomeone = 4,
    UsualTime = 5,
    AlmostFull = 6,
    SameProvince = 7,
    DefenderNeeded = 8,
    MidfielderNeeded = 9,
    ForwardNeeded = 10,
    Available = 11,
}

/// <summary>Günün dilimi, maçın başladığı yerel saate göre (alışkanlık sinyali).</summary>
public enum DaySlot { Morning = 1, Afternoon = 2, Evening = 3, Night = 4 }

/// <summary>
/// Önerinin oyuncu tarafı. <paramref name="Lines"/>: doldurabileceği hatlar (Dilim 27: son oynadığı maçlardaki yerinden, yoksa
/// profilinden tek hat; havuzda müsaitlikte seçtiği pozisyonlar). <paramref name="Strength"/>: <see cref="PlayerStrength"/>.
/// <paramref name="RecentSlots"/>: son oynadığı maçların günün hangi diliminde olduğu (en yenisi önce ya da sırasız; yalnızca sayılır).
/// </summary>
public sealed record FitPlayer(int DistrictId, int ProvinceId, IReadOnlyList<Position> Lines, double Strength, IReadOnlyList<DaySlot> RecentSlots);

/// <summary>
/// Önerinin maç tarafı. <paramref name="Gaps"/>: hat başına eksik (Dilim 27). <paramref name="AverageStrength"/>: kadrodaki
/// üyelerin ortalama gücü (bilinmiyorsa <c>null</c>). <paramref name="KnownPlayers"/>: oyuncunun birlikte oynadığı kaç kişi kadroda.
/// </summary>
public sealed record FitMatch(
    int DistrictId, int ProvinceId, DaySlot Slot, int MissingPlayers, LineGaps Gaps, double? AverageStrength, int KnownPlayers);

/// <summary>
/// Hat açığı (Dilim 27, D9): maçın dizilişlerinin istediği yer sayısı eksi kadroda o hatta oynayan. Hiçbiri sıfırın altına inmez
/// (fazla forvet eksik kaleciyi kapatmaz).
/// </summary>
public sealed record LineGaps(int Goalkeepers, int Defenders, int Midfielders, int Forwards)
{
    public static readonly LineGaps None = new(0, 0, 0, 0);

    public int Of(Position line) => line switch
    {
        Position.Goalkeeper => Goalkeepers,
        Position.Defender => Defenders,
        Position.Midfielder => Midfielders,
        _ => Forwards,
    };

    /// <summary>Açığı olan hatlar, kaleden forvete.</summary>
    public IReadOnlyList<Position> Open => [.. Enum.GetValues<Position>().Where(line => Of(line) > 0)];

    /// <summary>
    /// Takım başına diziliş: organizatörün seçtiği (büyüklüğe uyuyorsa), yoksa varsayılan (katalogdaki ilk). Karma maçta iki takım,
    /// rakipli maçta bir. Kadronun hattı: organizatörün koyduğu, yoksa tercih ettiği (üye) ya da yazılan pozisyon (+1); bilinmeyen
    /// +1 hiçbir hattı doldurmaz.
    /// </summary>
    public static LineGaps Of(MatchType type, int capacity, Formation? formationA, Formation? formationB, IEnumerable<Position> rosterLines)
    {
        ArgumentNullException.ThrowIfNull(rosterLines);
        var teamSize = MatchSizes.TeamSizeOf(type, capacity);
        var formations = type == MatchType.Mixed ? [formationA, formationB] : new[] { formationA };
        var have = rosterLines.GroupBy(l => l).ToDictionary(g => g.Key, g => g.Count());

        int Gap(Position line) =>
            Math.Max(0, formations.Sum(f => (f is not null && Formations.Fits(f, teamSize) ? f : Formations.For(teamSize)[0]).SlotsFor(line))
                        - have.GetValueOrDefault(line));

        return new LineGaps(Gap(Position.Goalkeeper), Gap(Position.Defender), Gap(Position.Midfielder), Gap(Position.Forward));
    }
}

/// <summary>Uygunluk puanı (0–100) ve gerekçeler, katkısı büyükten küçüğe.</summary>
public sealed record FitScore(int Points, IReadOnlyList<FitReason> Reasons);

/// <summary>
/// "Sana uygun maçlar" ve organizatöre davet önerisinin TEK puan fonksiyonu (Dilim 20, karar 20-1 B: kurallı, LLM'siz,
/// deterministik). Ağırlıklar elle seçildi (karar 20-4) ve burada durur; hiçbiri saklanmaz, her istekte hesaplanır.
/// Filtre (açık, dolu değil, ilişkin yok, aynı il) burada değil, sorguda: bu sınıf yalnızca sıralar.
/// </summary>
public static class MatchFit
{
    public const int SameDistrictPoints = 30;
    public const int SameProvincePoints = 10;
    public const int SimilarLevelPoints = 20;
    public const int NearLevelPoints = 10;
    /// <summary>Hat açığı (Dilim 27): kaleci sinyalinin yerini aldı, aynı puan.</summary>
    public const int LineNeededPoints = 20;

    /// <summary>Müsaitliği bu maçın gününü ve dilimini kapsıyor (Dilim 27, D9): filtre değil, en güçlü sinyal.</summary>
    public const int AvailablePoints = 25;
    public const int KnowsSomeonePoints = 10;
    public const int UsualTimePoints = 10;
    public const int AlmostFullPoints = 10;

    /// <summary>Bunun altındaki maç oyuncuya önerilmez (karar 20-4): "aynı ildeyim" tek başına öneri değildir.</summary>
    public const int Threshold = 30;

    /// <summary>Oyuncuya en fazla bu kadar öneri.</summary>
    public const int MaxSuggestions = 5;

    /// <summary>Ekranda gösterilen gerekçe sayısı (karar 20-5).</summary>
    public const int ShownReasons = 2;

    /// <summary>Alışkanlık için en az bu kadar geçmiş maç: daha azı tesadüf (soğuk başlangıç).</summary>
    public const int HabitMinMatches = 3;

    /// <summary>"Dolmak üzere": en fazla bu kadar eksik.</summary>
    public const int AlmostFullMissing = 2;

    /// <summary>Son kaç oynanan maçtaki yerinden hattı çıkarılır (Dilim 27, D9; dengelemenin penceresiyle aynı).</summary>
    public const int LineHistoryMatches = 5;

    /// <summary>
    /// Organizatöre gösterilebilen gerekçeler (karar 20-5): yalnızca organizatörün zaten bildiği şey, yani kendi maçının eksiği
    /// ("X lazım"). Seviye, ilçe, saat alışkanlığı ve müsaitliğin günü/ilçesi sıralamaya girer ama etikete çıkmaz.
    /// </summary>
    public static readonly IReadOnlySet<FitReason> VisibleToOrganizer = new HashSet<FitReason>
    {
        FitReason.GoalkeeperNeeded, FitReason.DefenderNeeded, FitReason.MidfielderNeeded, FitReason.ForwardNeeded,
    };

    /// <summary>Puanı eşit gerekçelerin gösterim sırası: eksik önce, sonra seviye, yer, tanıdık, saat, doluluk, il, müsaitlik.</summary>
    public static readonly IReadOnlyList<FitReason> TieOrder =
    [
        FitReason.GoalkeeperNeeded, FitReason.DefenderNeeded, FitReason.MidfielderNeeded, FitReason.ForwardNeeded,
        FitReason.SimilarLevel, FitReason.SameDistrict, FitReason.KnowsSomeone, FitReason.UsualTime, FitReason.AlmostFull,
        FitReason.SameProvince, FitReason.Available,
    ];

    private static readonly Dictionary<FitReason, int> TieRank = TieOrder.Select((reason, rank) => (reason, rank)).ToDictionary(x => x.reason, x => x.rank);

    /// <summary>Hattın gerekçesi.</summary>
    public static FitReason NeededReason(Position line) => line switch
    {
        Position.Goalkeeper => FitReason.GoalkeeperNeeded,
        Position.Defender => FitReason.DefenderNeeded,
        Position.Midfielder => FitReason.MidfielderNeeded,
        _ => FitReason.ForwardNeeded,
    };

    /// <summary>
    /// Oyuncunun oynadığı hat (D9): son <see cref="LineHistoryMatches"/> oynanan maçtaki yerlerinden en sık olanı (eşitlikte en
    /// yenisi; liste en yeniden eskiye), hiç yoksa profildeki pozisyonu.
    /// </summary>
    public static Position LineOf(IReadOnlyList<Position> recentLines, Position profile)
    {
        ArgumentNullException.ThrowIfNull(recentLines);
        var window = recentLines.Take(LineHistoryMatches).ToList();
        return window.Count == 0
            ? profile
            : window.GroupBy(l => l).OrderByDescending(g => g.Count()).ThenBy(g => window.IndexOf(g.Key)).First().Key;
    }

    /// <param name="available">Oyuncunun müsaitliği bu maçın gününü ve dilimini kapsıyor ve o dilimde başka maçı yok (Dilim 27).</param>
    public static FitScore Score(FitPlayer player, FitMatch match, bool available)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(match);

        var parts = new List<(FitReason Reason, int Points)>();

        if (player.DistrictId == match.DistrictId)
        {
            parts.Add((FitReason.SameDistrict, SameDistrictPoints));
        }
        else if (player.ProvinceId == match.ProvinceId)
        {
            parts.Add((FitReason.SameProvince, SameProvincePoints));
        }

        if (match.AverageStrength is { } average)
        {
            var gap = Math.Abs(player.Strength - average);
            if (gap <= 1)
            {
                parts.Add((FitReason.SimilarLevel, SimilarLevelPoints));
            }
            else if (gap <= 2)
            {
                parts.Add((FitReason.SimilarLevel, NearLevelPoints));
            }
        }

        // Hat açığı: kaleci önce (en kıt yer), sonra en büyük açık; oyuncunun doldurabileceği hatlardan.
        var needed = player.Lines
            .Where(line => match.Gaps.Of(line) > 0)
            .OrderByDescending(line => line == Position.Goalkeeper)
            .ThenByDescending(match.Gaps.Of)
            .ThenBy(line => line)
            .Select(line => (Position?)line)
            .FirstOrDefault();
        if (needed is { } line)
        {
            parts.Add((NeededReason(line), LineNeededPoints));
        }

        if (available)
        {
            parts.Add((FitReason.Available, AvailablePoints));
        }

        if (match.KnownPlayers > 0)
        {
            parts.Add((FitReason.KnowsSomeone, KnowsSomeonePoints));
        }

        if (UsualSlot(player.RecentSlots) == match.Slot)
        {
            parts.Add((FitReason.UsualTime, UsualTimePoints));
        }

        if (match.MissingPlayers is > 0 and <= AlmostFullMissing)
        {
            parts.Add((FitReason.AlmostFull, AlmostFullPoints));
        }

        var reasons = parts
            .OrderByDescending(p => p.Points)
            .ThenBy(p => TieRank[p.Reason])
            .Select(p => p.Reason)
            .ToList();

        return new FitScore(parts.Sum(p => p.Points), reasons);
    }

    /// <summary>
    /// Oyuncunun alışık olduğu dilim: en az <see cref="HabitMinMatches"/> maçın en az yarısı aynı dilimdeyse o dilim, yoksa
    /// <c>null</c>. 4 maçın 2'si akşam 2'si gece gibi bir eşitlikte iki dilim de yarıya ulaşır: o zaman alışkanlık yok sayılır
    /// (tahmin etmeyiz).
    /// </summary>
    public static DaySlot? UsualSlot(IReadOnlyList<DaySlot> recentSlots)
    {
        ArgumentNullException.ThrowIfNull(recentSlots);
        if (recentSlots.Count < HabitMinMatches)
        {
            return null;
        }

        var leaders = recentSlots
            .GroupBy(s => s)
            .Where(g => g.Count() * 2 >= recentSlots.Count)
            .Select(g => g.Key)
            .ToList();

        return leaders.Count == 1 ? leaders[0] : null;
    }

    /// <summary>Yerel saatin dilimi: sabah 12'ye kadar, öğleden sonra 17'ye, akşam 21'e, sonrası gece.</summary>
    public static DaySlot SlotOf(DateTimeOffset localTime) => localTime.Hour switch
    {
        < 12 => DaySlot.Morning,
        < 17 => DaySlot.Afternoon,
        < 21 => DaySlot.Evening,
        _ => DaySlot.Night,
    };
}
