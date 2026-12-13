using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Arkadaşlık yazma tarafı (Dilim 26). Kilit protokolü maçlardaki gibi: <see cref="LockPlayersAsync"/> transaction'daki ilk okuma,
/// sonra çiftin durumu ve sayılar okunur. Aynı çifte dokunan iki komut (Ahmet'in isteği ve Mert'in aynı anda Ahmet'e isteği,
/// kabul ve engel) sırayla çalışır.
/// </summary>
public interface IFriendRepository
{
    /// <summary>
    /// Oyuncuların profil satırlarını Id sırasıyla kilitler (FOR NO KEY UPDATE) ve kilitlenen, silinmemiş oyuncuların Id'lerini
    /// döner. Profili olmayan (admin) ya da silinmiş hesap dönmez. Transaction içinde ve ilk okuma olarak çağrılmalı.
    /// </summary>
    Task<IReadOnlySet<Guid>> LockPlayersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Çiftin arkadaşlığı, aralarında engel olup olmadığı ve iki yöndeki istek satırları (takip edilir).</summary>
    Task<FriendPair> GetPairAsync(Guid first, Guid second, CancellationToken cancellationToken);

    Task<int> CountFriendsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kişinin <paramref name="since"/>'den beri gönderdiği istek (saatlik sınır; geri çekilenler silindiği için sayılmaz).</summary>
    Task<int> CountRequestsSentSinceAsync(Guid senderId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Bağlantı satırı (takip edilir); yoksa <c>null</c>.</summary>
    Task<FriendLink?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken);

    /// <summary>Kişinin iptal edilmemiş bağlantılarını <paramref name="now"/> anıyla iptal eder (tek UPDATE, hemen).</summary>
    Task RevokeLinksAsync(Guid ownerId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Bu kişi ötekini engellemiş mi (tek yön).</summary>
    Task<bool> IsBlockedByAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken);

    /// <summary>Engeli kaldırır (tek DELETE, hemen); kaldırılan satır sayısı.</summary>
    Task<int> UnblockAsync(Guid blockerId, Guid blockedId, CancellationToken cancellationToken);

    /// <summary>İkisi arasındaki bekleyen maç davetlerinin maçları (biri organizatör, öteki davetli); takip etmez, kilitten önce.</summary>
    Task<IReadOnlyList<Guid>> ListPendingInvitationMatchIdsAsync(Guid first, Guid second, CancellationToken cancellationToken);

    /// <summary>İkisi arasındaki bekleyen maç davetleri (takip edilir; maçlar kilitlendikten sonra).</summary>
    Task<IReadOnlyList<MatchRequest>> GetPendingInvitationsAsync(Guid first, Guid second, CancellationToken cancellationToken);

    /// <summary>
    /// Saklama (KVKK): bekleme süresi bitmiş istekleri (ret <paramref name="rejectedBefore"/>'den önce, açık istek
    /// <paramref name="pendingCreatedBefore"/>'den önce gönderilmiş) ve <paramref name="linkEndedBefore"/>'den önce bitmiş
    /// bağlantıları siler; silinen satır sayısı.
    /// </summary>
    Task<int> DeleteObsoleteAsync(
        DateTimeOffset rejectedBefore, DateTimeOffset pendingCreatedBefore, DateTimeOffset linkEndedBefore, CancellationToken cancellationToken);

    void Add(UserBlock block);
    void Add(FriendLink link);
    void Add(FriendRequest request);
    void Add(Friendship friendship);
    void Remove(FriendRequest request);
    void Remove(Friendship friendship);
}

/// <summary>Arkadaşlık okuma tarafı (Dilim 26): projeksiyon, takip yok, hiçbir şey yazmaz.</summary>
public interface IFriendQueries
{
    /// <summary>Arkadaşlarım, ada göre. Herkes "Ad S." ve birinci pozisyonuyla (kodla aramadaki kadar; ayrıntı profilde).</summary>
    Task<IReadOnlyList<Queries.Friends.FriendResult>> ListAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kişiye gelen ve kişinin gönderdiği bütün istek satırları, karşı tarafın adı ve pozisyonuyla (süzme handler'da).</summary>
    Task<IReadOnlyList<Queries.Friends.FriendRequestRow>> ListRequestsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Arkadaşın profil satırı (A6): yalnızca <paramref name="viewerId"/> ile arkadaşsa; değilse <c>null</c>. Puan özeti burada
    /// değil (<see cref="IPlayerStatsQueries"/>).
    /// </summary>
    Task<Queries.Friends.FriendProfileRow?> GetProfileAsync(Guid viewerId, Guid friendId, CancellationToken cancellationToken);

    /// <summary>Kişinin iptal edilmemiş bağlantısı (süresi dolmuş olabilir); yoksa <c>null</c>.</summary>
    Task<Queries.Friends.FriendLinkRow?> GetOwnLinkAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Bağlantının sahibi ve durumu (önizleme ve kilitten önce çifti bilmek için); yoksa <c>null</c>.</summary>
    Task<Queries.Friends.FriendLinkRow?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken);

    /// <summary>
    /// Dilim 26 (V5): verilen maçların kadrosundaki arkadaşlarım; maç başına ada göre ilk arkadaşın "Ad S." adı ve sayısı. Arkadaşı
    /// olmayan maç sözlükte yok.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Queries.Matches.FriendsInMatchResult>> FriendsInMatchesAsync(
        Guid viewerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken);

    /// <summary>Kişiye gelen açık (süresi dolmamış) arkadaşlık isteği sayısı: sekmedeki rozet.</summary>
    Task<int> CountOpenIncomingRequestsAsync(Guid recipientId, DateTimeOffset sentAfter, CancellationToken cancellationToken);

    /// <summary>Arkadaşlar mı.</summary>
    Task<bool> AreFriendsAsync(Guid first, Guid second, CancellationToken cancellationToken);

    /// <summary>Engellediklerim, en yeni üstte ("Ad S.").</summary>
    Task<IReadOnlyList<Queries.Friends.BlockedPlayerResult>> ListBlocksAsync(Guid blockerId, CancellationToken cancellationToken);

    /// <summary>İki kişiden biri ötekini engellemiş mi.</summary>
    Task<bool> IsBlockedAsync(Guid first, Guid second, CancellationToken cancellationToken);

    /// <summary>Bir isteğin iki tarafı (kilitten önce çifti bilmek için); yoksa <c>null</c>.</summary>
    Task<(Guid SenderId, Guid RecipientId)?> GetRequestPairAsync(Guid requestId, CancellationToken cancellationToken);
}
