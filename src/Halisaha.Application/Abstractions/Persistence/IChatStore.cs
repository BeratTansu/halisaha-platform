using Halisaha.Application.Queries.Chat;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Sohbet (Dilim 32). Kimin neyi göreceği SQL'de süzülür: kadroda olmayan maçın, arkadaşın olmayan (ya da askıdaki) kişinin ve aranızda
/// engel olan birinin mesajı veritabanından çıkmaz.
/// </summary>
public interface IChatStore
{
    /// <summary>Maç yoksa <c>null</c>.</summary>
    Task<MatchChatFacts?> GetMatchAsync(Guid matchId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Etkin arkadaşımsa adı ve forması; değilse <c>null</c>.</summary>
    Task<ChatFriend?> GetFriendAsync(Guid userId, Guid friendId, CancellationToken cancellationToken);

    void Add(ChatMessage message);

    Task<int> CountSentSinceAsync(Guid senderId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Yeniden eskiye; <paramref name="before"/> doluysa yalnızca daha eskiler.</summary>
    Task<IReadOnlyList<ChatMessageRow>> ListMatchAsync(Guid matchId, Guid viewerId, DateTimeOffset? before, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatMessageRow>> ListDirectAsync(Guid viewerId, Guid friendId, DateTimeOffset? before, int take, CancellationToken cancellationToken);

    /// <summary>Sohbeti şu an görebilen kadro, <paramref name="actorId"/> dahil: etkin ve onunla arasında engel olmayan (Dilim 33).</summary>
    Task<IReadOnlyList<Guid>> ListMatchAudienceAsync(Guid matchId, Guid actorId, CancellationToken cancellationToken);

    /// <summary>Geri gitmez: daha eski bir an gönderilirse kayıt olduğu gibi kalır.</summary>
    /// <returns>Mesajı yeni görülen ve bunu bilebilecek ("görüldü" iki tarafta da açık) yazarlar.</returns>
    Task<IReadOnlyList<Guid>> MarkMatchReadAsync(Guid matchId, Guid userId, DateTimeOffset upTo, CancellationToken cancellationToken);

    /// <returns>Arkadaşımın yeni görülen ve "görüldü"sünü bilebileceği bir mesajı var mı.</returns>
    Task<bool> MarkDirectReadAsync(Guid userId, Guid friendId, DateTimeOffset upTo, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Bana <paramref name="now"/>'a kadar gönderilenler cihazıma ulaştı (Dilim 33). Geri gitmez.</summary>
    /// <returns>Mesajı yeni ulaşan yazarlar, sohbetiyle: tikleri değişecek.</returns>
    Task<IReadOnlyList<DeliveredThread>> MarkDeliveredAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>İçinde mesaj olan sohbetlerim, son mesajı yeni olan üstte. <paramref name="matchesAfter"/>: silinmeyi bekleyen eski maçlar yok.</summary>
    Task<IReadOnlyList<ConversationRow>> ListConversationsAsync(Guid userId, DateTimeOffset matchesAfter, CancellationToken cancellationToken);

    Task<int> CountUnreadAsync(Guid userId, DateTimeOffset matchesAfter, CancellationToken cancellationToken);

    /// <summary>
    /// Kendi mesajımı sil (Dilim 33): metin gider, satır kalır. Şu an göremediğim ya da başkasının yazdığı mesajda <c>null</c> döner;
    /// zaten silinmişse ilk silme anı değişmez.
    /// </summary>
    Task<MessagePlace?> DeleteMineAsync(Guid messageId, Guid senderId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Şu an görebildiğim, başkasının yazdığı mesaj (silinmişse metinsiz); değilse <c>null</c>.</summary>
    Task<VisibleMessage?> FindVisibleAsync(Guid messageId, Guid viewerId, CancellationToken cancellationToken);

    /// <returns>Silinen mesaj sayısı.</returns>
    Task<int> DeleteExpiredAsync(DateTimeOffset matchStartedBefore, DateTimeOffset directSentBefore, CancellationToken cancellationToken);
}
