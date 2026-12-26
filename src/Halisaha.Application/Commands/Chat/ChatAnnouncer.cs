using Halisaha.Application.Abstractions.Chat;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Abstractions.Phones;
using Halisaha.Application.Queries.Chat;
using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Commands.Chat;

/// <summary>
/// Kayıttan sonra ilgililere sinyal (Dilim 33). Alıcılar her seferinde veritabanından: kadrodan çıkan, engellenen ya da askıya alınan
/// kişinin açık bağlantısı dursa da ona sinyal gitmez. Transaction'ın dışında ve en son çağrılır; hatası isteği bozmaz, çünkü mesaj
/// yazılmıştır ve ekranlar kendiliğinden de yenilenir. İsteğin iptali de durdurmaz.
/// </summary>
public sealed class ChatAnnouncer(IChatStore chat, IChatSignals signals, ILogger<ChatAnnouncer> logger, IPhoneSignals? phones = null)
{
    /// <summary>Kadronun görebilenleri; yapanın öbür cihazları da.</summary>
    public Task MatchChangedAsync(Guid matchId, Guid actorId, ChatChange change, Guid? messageId = null) => QuietlyAsync(async () =>
    {
        var audience = await chat.ListMatchAudienceAsync(matchId, actorId, CancellationToken.None);
        if (change == ChatChange.Message)
        {
            phones?.Notify(audience.Where(id => id != actorId));
        }

        await signals.SendAsync(audience, new ChatSignal(change, matchId, null, messageId));
    });

    public Task DirectChangedAsync(Guid actorId, Guid friendId, ChatChange change, Guid? messageId = null) => QuietlyAsync(async () =>
    {
        if (change == ChatChange.Message)
        {
            phones?.Notify([friendId]);
        }

        await signals.SendAsync([friendId], new ChatSignal(change, null, actorId, messageId));
        await signals.SendAsync([actorId], new ChatSignal(change, null, friendId, messageId));
    });

    /// <summary>Yalnızca mesajı yeni görülenlere: kadro sohbetinde herkesin okuması herkese gitseydi mesaj başına yüzlerce sinyal olurdu.</summary>
    public Task MatchReadAsync(Guid matchId, IReadOnlyCollection<Guid> authors) => authors.Count == 0
        ? Task.CompletedTask
        : QuietlyAsync(() => signals.SendAsync(authors, new ChatSignal(ChatChange.Read, matchId, null, null)));

    public Task DirectReadAsync(Guid readerId, Guid authorId) =>
        QuietlyAsync(() => signals.SendAsync([authorId], new ChatSignal(ChatChange.Read, null, readerId, null)));

    /// <summary>Yalnızca yazarlara, her sohbet için bir sinyal.</summary>
    public Task DeliveredAsync(Guid receiverId, IReadOnlyCollection<DeliveredThread> threads) => threads.Count == 0
        ? Task.CompletedTask
        : QuietlyAsync(async () =>
        {
            foreach (var thread in threads.GroupBy(t => t.MatchId is null ? (null, t.AuthorId) : (t.MatchId, Guid.Empty)))
            {
                await signals.SendAsync(
                    [.. thread.Select(t => t.AuthorId)],
                    new ChatSignal(ChatChange.Delivered, thread.Key.MatchId, thread.Key.MatchId is null ? receiverId : null, null));
            }
        });

    private async Task QuietlyAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "A chat signal could not be sent; open screens will catch up on their next refresh.");
        }
    }
}
