using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Bir öneri gerekçesi (Dilim 20, karar 20-5). Sıra önemli: puanı eşit iki gerekçeden enum'da önce gelen önce gösterilir.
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
}

/// <summary>Günün dilimi, maçın başladığı yerel saate göre (alışkanlık sinyali).</summary>
public enum DaySlot { Morning = 1, Afternoon = 2, Evening = 3, Night = 4 }

/// <summary>
/// Önerinin oyuncu tarafı. <paramref name="Strength"/>: <see cref="PlayerStrength"/>. <paramref name="RecentSlots"/>: son oynadığı
/// maçların günün hangi diliminde olduğu (en yenisi önce ya da sırasız; yalnızca sayılır).
/// </summary>
public sealed record FitPlayer(int DistrictId, int ProvinceId, Position Position, double Strength, IReadOnlyList<DaySlot> RecentSlots);

/// <summary>
/// Önerinin maç tarafı. <paramref name="AverageStrength"/>: kadrodaki üyelerin ortalama gücü (bilinmiyorsa <c>null</c>).
/// <paramref name="KnownPlayers"/>: oyuncunun birlikte oynadığı kaç kişi kadroda.
/// </summary>
public sealed record FitMatch(
    int DistrictId, int ProvinceId, DaySlot Slot, int MissingPlayers, bool HasGoalkeeper, double? AverageStrength, int KnownPlayers);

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
    public const int GoalkeeperPoints = 20;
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

    /// <summary>
    /// Organizatöre gösterilebilen gerekçeler (karar 20-5): yalnızca organizatörün zaten bildiği şey. Seviye, ilçe ve saat
    /// alışkanlığı sıralamaya girer ama etikete çıkmaz: "Seviyesi yakın" demek gizli seviyeyi sızdırır.
    /// </summary>
    public static readonly IReadOnlySet<FitReason> VisibleToOrganizer = new HashSet<FitReason> { FitReason.GoalkeeperNeeded };

    public static FitScore Score(FitPlayer player, FitMatch match)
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

        if (!match.HasGoalkeeper && player.Position == Position.Goalkeeper)
        {
            parts.Add((FitReason.GoalkeeperNeeded, GoalkeeperPoints));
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
            .ThenBy(p => p.Reason)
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
