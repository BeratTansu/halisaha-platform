using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// Bir sohbet mesajı (Dilim 32): ya bir maçın kadrosuna (<see cref="MatchId"/>) ya da bir arkadaşa (<see cref="RecipientId"/>), tam biri
/// (veritabanında CHECK). Yalnızca metin. Düzenlenmez; gönderen silebilir (Dilim 33): metin gider, satır "Bu mesaj silindi" diye kalır.
/// Saklama süresi dolunca ya da gönderen hesabını silince satır da gider. Metin kişisel veridir: log'a yazılmaz.
/// </summary>
public class ChatMessage
{
    public Guid Id { get; private set; }

    public Guid SenderId { get; private set; }

    public Guid? MatchId { get; private set; }

    public Guid? RecipientId { get; private set; }

    public string Text { get; private set; } = "";

    public DateTimeOffset SentAt { get; private set; }

    /// <summary>Arkadaş mesajında alıcının okuduğu an; maç sohbetinde boş (kişi başına <see cref="MatchChatRead"/>).</summary>
    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>Gönderenin sildiği an (Dilim 33); doluysa <see cref="Text"/> boştur (veritabanında CHECK). Yazan tek yer ChatStore.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    private ChatMessage() { } // EF Core

    internal ChatMessage(Guid senderId, Guid? matchId, Guid? recipientId, string text, DateTimeOffset now)
    {
        if (senderId == Guid.Empty || (matchId is null) == (recipientId is null) || senderId == recipientId)
        {
            throw new ArgumentException("A message goes from a player to exactly one match or one other player.");
        }

        Id = Guid.NewGuid();
        (SenderId, MatchId, RecipientId, Text, SentAt) = (senderId, matchId, recipientId, text, now);
    }
}

/// <summary>Bir oyuncunun bir maç sohbetinde okuduğu son mesajın anı (Dilim 32); "5 kişi gördü" de buradan sayılır (Dilim 33). Satır yoksa kadroya girdiği andan beri okumadı sayılır.</summary>
public class MatchChatRead
{
    public Guid MatchId { get; private set; }

    public Guid UserId { get; private set; }

    public DateTimeOffset ReadUpTo { get; private set; }

    private MatchChatRead() { } // EF Core
}
