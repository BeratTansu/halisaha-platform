namespace Halisaha.Application.Abstractions.Chat;

public enum ChatChange
{
    Message = 1,
    Deleted = 2,

    /// <summary>Alıcının bir mesajı görüldü.</summary>
    Read = 3,

    /// <summary>Alıcının bir mesajı karşının cihazına ulaştı.</summary>
    Delivered = 4,
}

/// <summary>
/// "Bu sohbette bir şey değişti" (Dilim 33). Metin, ad ya da kimin yaptığı yok: alıcı sohbeti her zamanki uçtan okur, kimin neyi göreceği
/// orada süzülür. Yanlış kişiye gitse bile bir şey okutmaz.
/// </summary>
/// <param name="MatchId">Kadro sohbeti; birebirde boş.</param>
/// <param name="FriendId">Birebirde alıcının arkadaşı (alıcıya göre "karşı taraf"); kadro sohbetinde boş.</param>
/// <param name="MessageId">Yalnızca <see cref="ChatChange.Deleted"/>: ekranında eski sayfaları açık olan da silineni bulsun.</param>
public sealed record ChatSignal(ChatChange Change, Guid? MatchId, Guid? FriendId, Guid? MessageId);

/// <summary>Açık bağlantılara haber (Api'de SignalR). Bağlı olmayan alıcı atlanır: sohbeti açınca zaten okur.</summary>
public interface IChatSignals
{
    Task SendAsync(IReadOnlyCollection<Guid> recipients, ChatSignal signal);
}
