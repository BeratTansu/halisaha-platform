using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;

namespace Halisaha.Domain.Rules;

/// <summary>
/// Sohbet kuralları (Dilim 32, Karar 40). Maç sohbeti kadronundur: kadroda olan yazar ve okur, çıkan ya da çıkarılan artık göremez.
/// Birebir mesaj yalnızca arkadaşlar arasında; arkadaşlık bitince (engel de bitirir) konuşma iki tarafta da kapanır. Engelli iki kişi aynı
/// maçtaysa birbirinin mesajını görmez. Yalnızca metin.
/// Hata sırası: Şekil (400) → Kim (403/404) → Ne zaman (409) → hız (429).
/// </summary>
public static class ChatPolicy
{
    public const int MaxLength = 500;

    /// <summary>Kişi başına, bütün sohbetlerde birlikte.</summary>
    public const int MaxPerMinute = 20;

    /// <summary>Maç başladıktan sonra bu kadar yazılabilir ("formam sende kaldı"); sonra yalnızca okunur.</summary>
    public static readonly TimeSpan MatchWriteWindow = TimeSpan.FromDays(7);

    /// <summary>Maç sohbeti maçtan bu kadar sonra silinir (KVKK: en kısa işe yarar süre).</summary>
    public static readonly TimeSpan MatchRetention = TimeSpan.FromDays(30);

    /// <summary>Birebir mesaj gönderildikten bu kadar sonra silinir.</summary>
    public static readonly TimeSpan DirectRetention = TimeSpan.FromDays(90);

    /// <summary>Kontrol karakterleri (satır sonu dahil) boşluğa, uçlardaki boşluk atılır. Boşsa ya da uzunsa 400.</summary>
    public static string Clean(string? text)
    {
        var cleaned = new string([.. (text ?? "").Select(c => char.IsControl(c) ? ' ' : c)]).Trim();
        return cleaned.Length switch
        {
            0 => throw DomainException.Validation("chat.empty", "Write a message."),
            > MaxLength => throw DomainException.Validation("chat.too_long", $"A message can have at most {MaxLength} characters."),
            _ => cleaned,
        };
    }

    public static bool CanWriteToMatch(DateTimeOffset startsAt, DateTimeOffset now) => now <= startsAt + MatchWriteWindow;

    /// <param name="onRoster">Gönderen şu an kadroda mı.</param>
    /// <param name="sentLastMinute">Gönderenin son bir dakikadaki bütün mesajları.</param>
    public static ChatMessage ToMatch(
        Guid senderId, Guid matchId, string text, bool onRoster, DateTimeOffset startsAt, int sentLastMinute, DateTimeOffset now)
    {
        if (!onRoster)
        {
            throw NotOnRoster();
        }

        if (!CanWriteToMatch(startsAt, now))
        {
            throw DomainException.Conflict("chat.closed", "The chat of this match is closed; it can only be read.");
        }

        EnsureNotTooFast(sentLastMinute);
        return new ChatMessage(senderId, matchId, null, text, now);
    }

    public static ChatMessage ToFriend(Guid senderId, Guid friendId, string text, bool areFriends, int sentLastMinute, DateTimeOffset now)
    {
        if (!areFriends)
        {
            throw Errors.FriendErrors.NotFriend();
        }

        EnsureNotTooFast(sentLastMinute);
        return new ChatMessage(senderId, null, friendId, text, now);
    }

    public static DomainException NotOnRoster() =>
        DomainException.Forbidden("chat.not_on_roster", "Only players on the roster can use the match chat.");

    private static void EnsureNotTooFast(int sentLastMinute)
    {
        if (sentLastMinute >= MaxPerMinute)
        {
            throw DomainException.TooManyRequests("chat.too_fast", "Too many messages in a minute. Wait a little.");
        }
    }
}
