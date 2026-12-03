using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>Oyun puanı özeti: ortalama (bir ondalık) ve kaç puandan hesaplandığı.</summary>
public sealed record RatingSummary(double Average, int Count);

/// <summary>Güvenilirlik özeti: son uygun maçlardan kaçına geldi.</summary>
public sealed record ReliabilitySummary(int Present, int Total);

/// <summary>Bir oyuncunun özeti; eşiğin altındaki kısım <c>null</c>.</summary>
public sealed record PlayerStatsSummary(RatingSummary? Rating, ReliabilitySummary? Reliability);

/// <summary>
/// Puan ve güvenilirliği ham sayımlardan özetleyen tek yer (Karar 4: saklanmaz, hesaplanır). Hangi kayıtların sayılacağı
/// (iki taraf da güncel olarak "geldi"; tamamlanmış, işaretli, organizatör olmayan katılım; son N maç) sorgunun işi;
/// eşikler ve yuvarlama burada. Saf fonksiyon: veritabanı bilmez.
/// </summary>
public static class PlayerStats
{
    /// <param name="ratingCount">Sayılan puan adedi.</param>
    /// <param name="ratingAverage">Sayılan puanların ortalaması; puan yoksa <c>null</c>.</param>
    /// <param name="recentAttendance">Son uygun maçlardaki yoklama, en yeniden eskiye; en fazla <see cref="MatchRules.ReliabilityWindow"/>.</param>
    public static PlayerStatsSummary Summarize(int ratingCount, double? ratingAverage, IReadOnlyCollection<Attendance> recentAttendance)
    {
        ArgumentNullException.ThrowIfNull(recentAttendance);

        if (recentAttendance.Count > MatchRules.ReliabilityWindow || recentAttendance.Any(a => a is not (Attendance.Present or Attendance.Absent)))
        {
            throw new ArgumentException("Recent attendance holds only marked records of the reliability window.", nameof(recentAttendance));
        }

        var rating = ratingCount >= MatchRules.MinRatingsForAverage && ratingAverage is { } average
            ? new RatingSummary(Math.Round(average, 1, MidpointRounding.AwayFromZero), ratingCount)
            : null;

        var reliability = recentAttendance.Count >= MatchRules.MinMatchesForReliability
            ? new ReliabilitySummary(recentAttendance.Count(a => a == Attendance.Present), recentAttendance.Count)
            : null;

        return new PlayerStatsSummary(rating, reliability);
    }
}
