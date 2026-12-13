using Halisaha.Domain.Common;

namespace Halisaha.Domain.Errors;

/// <summary>
/// Arkadaşlık hataları (Dilim 26). Engel ve "30 gün bekle" aynı hatayı verir (<see cref="Unavailable"/>): engellenen kişi
/// engellendiğini öğrenmez (A7), yalnızca "şu an gönderilemiyor" görür. Başkasının isteği ya da arkadaşlığı 404'tür: var mı
/// yok mu sızmaz.
/// </summary>
public static class FriendErrors
{
    public static DomainException Self() =>
        DomainException.Validation("friend.self", "You cannot add yourself as a friend.");

    public static DomainException AlreadyFriends() =>
        DomainException.Conflict("friend.already_friends", "You are already friends.");

    /// <summary>Bu kişiye açık bir isteğin var; cevap ya da geri çekmen bekleniyor.</summary>
    public static DomainException RequestPending() =>
        DomainException.Conflict("friend.request_pending", "You have already sent a friend request to this player.");

    /// <summary>Engel (iki yönden biri) ya da sonuçlanmayan isteğin üstünden 30 gün geçmedi (B2). İkisi ayırt edilmez.</summary>
    public static DomainException Unavailable() =>
        DomainException.Conflict("friend.request_unavailable", "A friend request cannot be sent to this player right now.");

    /// <summary>İki taraftan birinin arkadaş sayısı sınırda.</summary>
    public static DomainException LimitReached() =>
        DomainException.Conflict("friend.limit_reached", $"A player can have at most {Rules.FriendshipPolicy.MaxFriends} friends.");

    /// <summary>Son bir saatte çok istek (kişi başına).</summary>
    public static DomainException TooManyRequests() =>
        DomainException.TooManyRequests("friend.too_many_requests", "Too many friend requests in the last hour. Try again later.");

    /// <summary>Böyle açık bir istek yok ya da sana ait değil (404: başkasının isteği sızmaz).</summary>
    public static DomainException RequestNotFound() =>
        DomainException.NotFound("friend.request_not_found", "No open friend request was found.");

    /// <summary>Bu kişi arkadaşın değil (404: var olup olmadığı sızmaz).</summary>
    public static DomainException NotFriend() =>
        DomainException.NotFound("friend.not_found", "This player is not your friend.");

    public static DomainException BlockSelf() =>
        DomainException.Validation("block.self", "You cannot block yourself.");

    /// <summary>Bağlantı yok, süresi doldu, iptal edildi ya da sahibi seni engelledi; hepsi aynı (A7).</summary>
    public static DomainException LinkInvalid() =>
        DomainException.NotFound("friend.link_invalid", "This invite link is no longer valid.");
}
