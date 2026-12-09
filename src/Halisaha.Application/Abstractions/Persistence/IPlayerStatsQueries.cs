using Halisaha.Domain.Enums;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Bir oyuncunun ham sayımları; özetini <c>PlayerStats.Summarize</c> çıkarır. <paramref name="SkillLevel"/> (Dilim 18): profildeki
/// seviyesi, takım dengelemedeki gücü için (<c>PlayerStrength</c>); aynı satırdan okunur, ayrı sorgu gerekmez.
/// </summary>
public sealed record PlayerStatsSnapshot(int RatingCount, double? RatingAverage, IReadOnlyList<Attendance> RecentAttendance, int? SkillLevel = null);

/// <summary>Oyun puanı ve güvenilirlik sayımları (Dilim 9). Saklanmaz, her okumada ham kayıtlardan (Karar 4).</summary>
public interface IPlayerStatsQueries
{
    /// <summary>
    /// Verilen oyuncuların sayımları, tek SQL komutunda. Puan: aldığı ve hem puanlayanın hem kendisinin o maçta GÜNCEL
    /// olarak "geldi" olduğu puanlar (yoklama düzeltilirse ortalama kendiliğinden düzelir). Güvenilirlik: tamamlanmış,
    /// "geldi" ya da "gelmedi" işaretli, organizatörü olmadığı maçlardaki son
    /// <see cref="Domain.Rules.MatchRules.ReliabilityWindow"/> kayıt (Karar 1, E kuralı). Profili olmayan Id sözlükte yoktur.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, PlayerStatsSnapshot>> GetAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken);
}
