using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Başvuru ve davetler (MatchRequest). Kilit protokolünde maç kilitlendikten SONRA çağrılır: istekler maçın değişebilir
/// verisidir. Kaydetmez: SaveChanges ve commit <see cref="IUnitOfWork"/>'ün işidir.
/// </summary>
public interface IMatchRequestRepository
{
    /// <summary>
    /// Bu maç ile bu oyuncu arasındaki bütün istekler (her tür, her durum): Apply ve Invite'ın "bekleyen var mı / daha
    /// önce reddedildi mi" kararları bunlara bakar. Yalnızca okunur, izlenmez.
    /// </summary>
    Task<IReadOnlyList<MatchRequest>> GetPairHistoryAsync(Guid matchId, Guid playerId, CancellationToken cancellationToken);

    /// <summary>
    /// İsteği izlenen hâliyle yükler; yoksa ya da <paramref name="matchId"/> maçına ait değilse <c>null</c>. Route iki
    /// Id'yi birlikte taşır (<c>/matches/{matchId}/requests/{requestId}</c>): başka maçın isteği burada bulunamaz.
    /// </summary>
    Task<MatchRequest?> GetAsync(Guid requestId, Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Maçın bekleyen davet sayısı (Dilim 10, karar 2B). Maç kilitlendikten sonra sayılır: iki davet aynı son boş yeri
    /// tutamaz (kapasite gibi, "aynı sayıya bakan her işlem aynı kilidi alır").
    /// </summary>
    Task<int> CountPendingInvitationsAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Oyuncunun bu maçlardaki bekleyen istekleri, izlenen hâliyle (Dilim 17, hesap silme). Maçlar kilitlendikten sonra
    /// çağrılır.
    /// </summary>
    Task<IReadOnlyList<MatchRequest>> GetPendingOfPlayerAsync(Guid playerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken);

    /// <summary>Maça bekleyen başvurusu ya da daveti olan oyuncular (Dilim 38: maç değişince onlara da haber).</summary>
    Task<IReadOnlyList<Guid>> GetPendingPlayerIdsAsync(Guid matchId, CancellationToken cancellationToken);

    void Add(MatchRequest request);
}
