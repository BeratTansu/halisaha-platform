using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Oyuncunun yakın geçmişteki bir maçı, oynanan kadrodan (Dilim 22): o maçın kimliği, takımı, hattı, hattaki sırası ve takımının
/// oynadığı diziliş. Taraf (sol/sağ) bunlardan hesaplanır (<see cref="PlayedRoles"/>).
/// </summary>
public sealed record PlayedSlotRecord(Guid MatchId, Team Team, Position Line, int Order, Formation Formation);

/// <summary>
/// Takım dengelemenin bir üye için okuduğu her şey (Dilim 25), güç dışında (güç <see cref="IPlayerStatsQueries"/>'ten):
/// pozisyonları ve tarafı; profil sorularından özellikleri (cevaplamadıysa hepsi seviyesi); maçlarda aldığı özellik puanları;
/// son <see cref="IBalanceProfileQueries.RecentWindow"/> oynadığı maçtaki yeri.
/// </summary>
public sealed record BalanceProfileSnapshot(
    Position Primary,
    Position? Secondary,
    PlayingSide Side,
    IReadOnlyList<AttributeScore> Assessed,
    IReadOnlyList<AttributeEvidence> Ratings,
    IReadOnlyList<PlayedSlotRecord> Recent);

public interface IBalanceProfileQueries
{
    /// <summary>Kaç oynanmış maça bakılır (alıştığı yer ve son takım arkadaşları).</summary>
    const int RecentWindow = 5;

    /// <summary>
    /// Verilen üyelerin dengeleme verisi. Özellik puanları oyun puanıyla aynı kuralla sayılır: puanlayan da puanlanan da o maçta
    /// şu an "geldi". Yakın geçmiş: tamamlanmış ve oynanan kadrosu olan, en yeniden geriye <see cref="RecentWindow"/> maç.
    /// Profili olmayan Id sözlükte yoktur.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, BalanceProfileSnapshot>> GetAsync(IReadOnlyCollection<Guid> playerIds, CancellationToken cancellationToken);
}
