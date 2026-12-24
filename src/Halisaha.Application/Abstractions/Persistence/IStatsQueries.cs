using Halisaha.Application.Queries.Stats;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Skor, gol ve asist okumaları (Dilim 30). İstatistiğe yalnızca tamamlanmış maçta, hâlâ "geldi" olan oyuncunun ONAYLANMIŞ değeri
/// girer; toplamlar saklanmaz, her okumada ham kayıtlardan. Her metot tek SQL komutu.
/// </summary>
public interface IStatsQueries
{
    /// <summary>Bir maçın skoru, herkesin beyanı ve onayı; maç yoksa <c>null</c>. Kime ne gösterileceğine handler karar verir.</summary>
    Task<MatchStatsSnapshot?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>Oyuncuların toplamları. Profili olmayan Id sözlükte yok.</summary>
    Task<IReadOnlyDictionary<Guid, PlayerTotals>> GetTotalsAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken);

    /// <summary>"Geldi" olduğum tamamlanmış maçlar, yeniden eskiye.</summary>
    Task<IReadOnlyList<PlayedMatchRow>> ListPlayedAsync(Guid playerId, int skip, int take, CancellationToken cancellationToken);

    /// <summary>
    /// Sıralamaya girenler: ben ve profilini arkadaşlarına açık tutan etkin arkadaşlarım (B5: gizli profilin sayıları görünmez).
    /// </summary>
    Task<IReadOnlyList<RankedPlayerRow>> ListRankedAsync(Guid viewerId, CancellationToken cancellationToken);
}
