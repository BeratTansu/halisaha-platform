using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Bir çiftin bugünkü durumu (Dilim 26): arkadaşlıkları, aralarında engel var mı (iki yönden biri) ve iki yöndeki bütün istek
/// satırları. Handler çifti kilitledikten sonra okur.
/// </summary>
public sealed record FriendPair(Friendship? Friendship, bool Blocked, IReadOnlyCollection<FriendRequest> Requests);

/// <summary>
/// İstek göndermenin sonucu: ya yeni istek (<see cref="Created"/>) ya da karşı taraf zaten istek atmışsa doğrudan arkadaşlık
/// (<see cref="Friendship"/>). <see cref="Removed"/>: silinecek eski satırlar (tüketilen karşı istek, beklemesi bitmiş eski istek).
/// </summary>
public sealed record FriendRequestOutcome(FriendRequest? Created, Friendship? Friendship, IReadOnlyList<FriendRequest> Removed);

/// <summary>
/// Engellemenin sonucu (B4): yeni engel satırı (zaten engelliyse <c>null</c>), biten arkadaşlık ve silinecek açık istekler. Maç
/// davetlerinin geri çekilmesi maç kuralıyla (<see cref="RequestPolicy.WithdrawForBlock"/>).
/// </summary>
public sealed record BlockOutcome(UserBlock? Created, Friendship? EndedFriendship, IReadOnlyList<FriendRequest> RemovedRequests);

/// <summary>
/// Arkadaşlık kuralları (Dilim 26). Saf: sayıları ve çiftin durumunu handler verir. Sıra her yerde: kim (kendin mi) → engel →
/// bugünkü durum (arkadaş mı, açık istek) → geçmiş (30 gün) → sınırlar.
/// </summary>
public static class FriendshipPolicy
{
    /// <summary>Kişi başına en fazla arkadaş (kötüye kullanım sınırı; gerçek kullanıcı buna yaklaşmaz).</summary>
    public const int MaxFriends = 500;

    /// <summary>Son bir saatte gönderilebilecek istek.</summary>
    public const int MaxRequestsPerHour = 20;

    /// <summary>Cevapsız istek bu süre sonra "sonuçlanmadı" olur (B2).</summary>
    public static readonly TimeSpan RequestLifetime = TimeSpan.FromDays(90);

    /// <summary>Sonuçlanan istek gönderene "Sonuçlanmadı" olarak bu kadar görünür, sonra listeden düşer (B2).</summary>
    public static readonly TimeSpan ClosedVisibleFor = TimeSpan.FromDays(7);

    /// <summary>Sonuçlanan istekten sonra aynı kişiye yeni istek için bekleme (B2).</summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromDays(30);

    /// <summary>
    /// Engelle (A7, B4). Arkadaşlık biter, iki yöndeki açık istekler silinir; hiçbirine bildirim gitmez. Tekrar engellemek zararsız.
    /// Aynı maçta oynamaya dokunmaz.
    /// </summary>
    public static BlockOutcome Block(Guid blockerId, Guid blockedId, FriendPair pair, bool alreadyBlockedByMe, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pair);
        if (blockerId == blockedId)
        {
            throw FriendErrors.BlockSelf();
        }

        EnsurePair(pair, blockerId, blockedId);
        return new BlockOutcome(
            alreadyBlockedByMe ? null : new UserBlock(blockerId, blockedId, now),
            pair.Friendship,
            PendingRows(pair));
    }

    /// <summary>Arkadaşın seviyesi bu kadar sayılan puandan sonra görünür (A6); öncesinde "Henüz belli değil".</summary>
    public const int MinRatingsForVisibleLevel = 3;

    /// <summary>
    /// Arkadaş profilinde görünen seviye (A6): en az 3 sayılan puandan sonra güç (seviye + puanlar, dengelemedeki formül), en yakın
    /// tam sayı; öncesinde <c>null</c>. Ondalık, tek tek puanlar ve özellikler hiç görünmez.
    /// </summary>
    public static int? VisibleLevel(int skillLevel, double? ratingAverage, int ratingCount) =>
        ratingCount >= MinRatingsForVisibleLevel
            ? (int)Math.Round(PlayerStrength.Of(skillLevel, ratingAverage, ratingCount), MidpointRounding.AwayFromZero)
            : null;

    /// <summary>Kodla istek gönder. Karşı taraf sana açık istek atmışsa ikisi birden kabul sayılır: arkadaş olursunuz.</summary>
    public static FriendRequestOutcome Send(
        Guid senderId, Guid recipientId, FriendPair pair, int senderFriends, int recipientFriends, int sentLastHour, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(pair);
        if (senderId == recipientId)
        {
            throw FriendErrors.Self();
        }

        EnsurePair(pair, senderId, recipientId);

        if (pair.Blocked)
        {
            throw FriendErrors.Unavailable();
        }

        if (pair.Friendship is not null)
        {
            throw FriendErrors.AlreadyFriends();
        }

        // Mert sana zaten istek atmış: senin isteğin onunkini kabul etmek demek (iki açık istek olmaz).
        if (pair.Requests.FirstOrDefault(r => r.SenderId == recipientId && r.IsOpenAt(now)) is { } incoming)
        {
            EnsureRoom(senderFriends, recipientFriends);
            var friendship = new Friendship(recipientId, senderId, FriendshipSource.Code, NotificationType.FriendRequestAccepted, now);
            return new FriendRequestOutcome(null, friendship, PendingRows(pair));
        }

        var outgoing = pair.Requests.Where(r => r.SenderId == senderId).ToList();
        if (outgoing.Any(r => r.IsOpenAt(now)))
        {
            throw FriendErrors.RequestPending();
        }

        if (outgoing.Any(r => r.ClosedAt(now) is { } closedAt && now < closedAt + Cooldown))
        {
            throw FriendErrors.Unavailable();
        }

        if (sentLastHour >= MaxRequestsPerHour)
        {
            throw FriendErrors.TooManyRequests();
        }

        EnsureRoom(senderFriends, recipientFriends);

        // Beklemesi bitmiş eski istekler (ret ya da süresi dolmuş) yeni isteğe yer açar: çiftin bir yönde tek satırı olur.
        return new FriendRequestOutcome(new FriendRequest(senderId, recipientId, now), null, outgoing);
    }

    /// <summary>İsteği alan kabul eder. Handler bundan sonra çiftin bütün istek satırlarını siler.</summary>
    public static Friendship Accept(FriendRequest request, Guid actorId, FriendPair pair, int actorFriends, int senderFriends, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(pair);
        EnsureRecipientOfOpen(request, actorId, now);
        EnsurePair(pair, request.SenderId, request.RecipientId);

        // Engel konunca istekler silinir (B4); buraya gelmesi beklenmez. Gelirse istek "yok"tur, engel sızmaz.
        if (pair.Blocked)
        {
            throw FriendErrors.RequestNotFound();
        }

        if (pair.Friendship is not null)
        {
            throw FriendErrors.AlreadyFriends();
        }

        EnsureRoom(actorFriends, senderFriends);
        return new Friendship(request.SenderId, actorId, FriendshipSource.Code, NotificationType.FriendRequestAccepted, now);
    }

    /// <summary>İsteği alan reddeder. Gönderene bildirim gitmez (B3).</summary>
    public static void Reject(FriendRequest request, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureRecipientOfOpen(request, actorId, now);
        request.Reject(now);
    }

    /// <summary>
    /// Gönderen açık isteğini geri çeker; handler satırı siler (bekleme yok: kendi kararı). Sonuçlanmış istek geri çekilemez,
    /// yoksa geri çekmek 30 günlük beklemeyi atlatırdı.
    /// </summary>
    public static void EnsureCanWithdraw(FriendRequest request, Guid actorId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.SenderId != actorId || !request.IsOpenAt(now))
        {
            throw FriendErrors.RequestNotFound();
        }
    }

    /// <summary>
    /// Davet bağlantısıyla katıl (A1, B1: bağlantı sayfasındaki tek dokunuş). Zaten arkadaşsanız <c>null</c> (hata değil: aynı
    /// bağlantıya iki kez dokunmak zararsız). Engel varsa bağlantı "geçersiz" görünür (A7). 30 günlük bekleme bağlantıya
    /// uygulanmaz: bağlantıyı sahibi paylaştı.
    /// </summary>
    public static Friendship? JoinByLink(
        FriendLink link, Guid joinerId, FriendPair pair, int ownerFriends, int joinerFriends, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(pair);
        if (!link.IsActiveAt(now))
        {
            throw FriendErrors.LinkInvalid();
        }

        if (link.OwnerId == joinerId)
        {
            throw FriendErrors.Self();
        }

        EnsurePair(pair, link.OwnerId, joinerId);

        if (pair.Blocked)
        {
            throw FriendErrors.LinkInvalid();
        }

        if (pair.Friendship is not null)
        {
            return null;
        }

        EnsureRoom(ownerFriends, joinerFriends);
        link.CountJoin();
        return new Friendship(link.OwnerId, joinerId, FriendshipSource.Link, NotificationType.FriendLinkJoined, now);
    }

    /// <summary>Gönderenin "Gönderilenler" listesinde mi: açık, ya da sonuçlanalı 7 gün olmadı ("Sonuçlanmadı").</summary>
    public static bool IsVisibleToSender(FriendRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.IsOpenAt(now) || (request.ClosedAt(now) is { } closedAt && now < closedAt + ClosedVisibleFor);
    }

    /// <summary>Temizlik: bekleme süresi bitmiş istek artık hiçbir kurala girmez ve silinebilir (KVKK: gereğinden uzun tutulmaz).</summary>
    public static bool IsObsolete(FriendRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.ClosedAt(now) is { } closedAt && now >= closedAt + Cooldown;
    }

    private static void EnsureRecipientOfOpen(FriendRequest request, Guid actorId, DateTimeOffset now)
    {
        if (request.RecipientId != actorId || !request.IsOpenAt(now))
        {
            throw FriendErrors.RequestNotFound();
        }
    }

    private static void EnsureRoom(int firstFriends, int secondFriends)
    {
        if (firstFriends >= MaxFriends || secondFriends >= MaxFriends)
        {
            throw FriendErrors.LimitReached();
        }
    }

    private static IReadOnlyList<FriendRequest> PendingRows(FriendPair pair) =>
        pair.Requests.Where(r => r.Status == FriendRequestStatus.Pending).ToList();

    private static void EnsurePair(FriendPair pair, Guid first, Guid second)
    {
        if (pair.Friendship is { } friendship && !(friendship.Involves(first) && friendship.Involves(second)))
        {
            throw new ArgumentException("The friendship belongs to another pair.", nameof(pair));
        }

        if (pair.Requests.Any(r => !((r.SenderId == first && r.RecipientId == second) || (r.SenderId == second && r.RecipientId == first))))
        {
            throw new ArgumentException("A request belongs to another pair.", nameof(pair));
        }
    }
}
