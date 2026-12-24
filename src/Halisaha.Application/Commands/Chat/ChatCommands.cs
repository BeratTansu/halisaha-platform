using Halisaha.Application.Abstractions.Chat;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Errors;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Chat;

public sealed record SendMatchMessageCommand(Guid ActorId, Guid MatchId, string? Text)
{
    // Metin kişisel veri: ToString'de görünmez.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, MatchId = {MatchId}, Length = {Text?.Length}");
        return true;
    }
}

/// <summary>
/// 400 <c>chat.empty</c>, <c>chat.too_long</c>; 403 <c>profile.required</c>, <c>chat.not_on_roster</c>; 404 maç yok; 409 <c>chat.closed</c>
/// (maçtan 7 gün sonra); 429 <c>chat.too_fast</c> (dakikada 20). Maç kilidi yok: mesaj maçı değiştirmez.
/// </summary>
public sealed class SendMatchMessageHandler(
    IChatStore chat, IFriendRepository players, IUnitOfWork unitOfWork, TimeProvider timeProvider, ChatAnnouncer announcer)
{
    public async Task<Guid> HandleAsync(SendMatchMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var text = ChatPolicy.Clean(command.Text);
        var id = await ChatSteps.SendAsync(unitOfWork, players, chat, command.ActorId, [command.ActorId], timeProvider, async (sent, now, ct) =>
        {
            var match = await chat.GetMatchAsync(command.MatchId, command.ActorId, ct) ?? throw MatchQueryErrors.NotFound();
            return ChatPolicy.ToMatch(command.ActorId, command.MatchId, text, match.OnRoster, match.StartsAt, sent, now);
        }, cancellationToken);
        await announcer.MatchChangedAsync(command.MatchId, command.ActorId, ChatChange.Message);
        return id;
    }
}

public sealed record SendDirectMessageCommand(Guid ActorId, Guid FriendId, string? Text)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, FriendId = {FriendId}, Length = {Text?.Length}");
        return true;
    }
}

/// <summary>Yalnızca arkadaşa. 400, 403 <c>profile.required</c>, 404 <c>friend.not_found</c>, 429 yukarıdakiyle aynı.</summary>
public sealed class SendDirectMessageHandler(
    IChatStore chat, IFriendRepository players, IUnitOfWork unitOfWork, TimeProvider timeProvider, ChatAnnouncer announcer)
{
    public async Task<Guid> HandleAsync(SendDirectMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var text = ChatPolicy.Clean(command.Text);
        // İkisi de kilitli: tam o sırada engelleyen ya da arkadaşlıktan çıkaran kişiye mesaj düşmez (o komutlar da aynı iki satırı kilitler).
        var id = await ChatSteps.SendAsync(unitOfWork, players, chat, command.ActorId, [command.ActorId, command.FriendId], timeProvider, async (sent, now, ct) =>
        {
            var friend = await chat.GetFriendAsync(command.ActorId, command.FriendId, ct);
            return ChatPolicy.ToFriend(command.ActorId, command.FriendId, text, friend is not null, sent, now);
        }, cancellationToken);
        await announcer.DirectChangedAsync(command.ActorId, command.FriendId, ChatChange.Message);
        return id;
    }
}

internal static class ChatSteps
{
    /// <summary>
    /// Önce gönderenin profil satırı kilitlenir: aynı anda gelen istekler sıraya girer, hız sınırı paralel istekle aşılamaz. Askıdaki ve
    /// silinmiş hesap, elinde geçerli token kalsa da yazamaz (403 <c>profile.required</c>).
    /// </summary>
    public static async Task<Guid> SendAsync(
        IUnitOfWork unitOfWork, IFriendRepository players, IChatStore chat, Guid senderId, Guid[] locks, TimeProvider timeProvider,
        Func<int, DateTimeOffset, CancellationToken, Task<ChatMessage>> create, CancellationToken cancellationToken)
    {
        var id = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var active = await players.LockPlayersAsync(locks, ct);
            if (!active.Contains(senderId))
            {
                throw ProfileErrors.Required();
            }

            var now = timeProvider.GetUtcNow();
            var message = await create(await chat.CountSentSinceAsync(senderId, now.AddMinutes(-1), ct), now, ct);
            chat.Add(message);
            id = message.Id;
        }, cancellationToken);
        return id;
    }
}

/// <summary>"Buraya kadar okudum": ekrandaki en yeni mesajın zamanı. Arada gelen yenisi okunmamış kalır.</summary>
public sealed record MarkMatchChatReadCommand(Guid ActorId, Guid MatchId, DateTimeOffset? UpTo);

public sealed class MarkMatchChatReadHandler(IChatStore chat, TimeProvider timeProvider, ChatAnnouncer announcer)
{
    public async Task HandleAsync(MarkMatchChatReadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var match = await chat.GetMatchAsync(command.MatchId, command.ActorId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        if (!match.OnRoster)
        {
            throw ChatPolicy.NotOnRoster();
        }

        var now = timeProvider.GetUtcNow();
        var seen = await chat.MarkMatchReadAsync(
            command.MatchId, command.ActorId, command.UpTo is { } t && t < now ? t.ToUniversalTime() : now, cancellationToken);
        await announcer.MatchReadAsync(command.MatchId, seen);
    }
}

public sealed record MarkDirectChatReadCommand(Guid ActorId, Guid FriendId, DateTimeOffset? UpTo);

/// <summary>Yalnızca bana gelenler okunur (filtre alıcı). Gönderen "görüldü" bilgisini iki tarafın ayarı da açıksa görür (Dilim 33).</summary>
public sealed class MarkDirectChatReadHandler(IChatStore chat, TimeProvider timeProvider, ChatAnnouncer announcer)
{
    public async Task HandleAsync(MarkDirectChatReadCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var now = timeProvider.GetUtcNow();
        var seen = await chat.MarkDirectReadAsync(
            command.ActorId, command.FriendId, command.UpTo is { } t && t < now ? t.ToUniversalTime() : now, now, cancellationToken);
        if (seen)
        {
            await announcer.DirectReadAsync(command.ActorId, command.FriendId);
        }
    }
}

public sealed record MarkMessagesDeliveredCommand(Guid ActorId);

/// <summary>
/// "Uygulamam şu ana kadarki mesajları aldı" (Dilim 33, iki gri tik). İstemci söyler: sunucunun açık sandığı bağlantı uyuyan bir telefonda
/// ölmüş olabilir. Zamanı sunucu koyar. "Görüldü" ayarından bağımsız.
/// </summary>
public sealed class MarkMessagesDeliveredHandler(IChatStore chat, TimeProvider timeProvider, ChatAnnouncer announcer)
{
    public async Task HandleAsync(MarkMessagesDeliveredCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await announcer.DeliveredAsync(
            command.ActorId, await chat.MarkDeliveredAsync(command.ActorId, timeProvider.GetUtcNow(), cancellationToken));
    }
}

public sealed record ReportMessageCommand(Guid ActorId, Guid MessageId, ReportReason Reason, string? Note)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"ActorId = {ActorId}, MessageId = {MessageId}, Reason = {Reason}");
        return true;
    }
}

/// <summary>
/// Mesajdan bildir (Dilim 32): mesajın metni bildirime kopyalanır, gönderen engellenir; bildirmenin bütün kuralları aynı
/// (<see cref="ReportPlayerHandler"/>). Göremediğin, kendi ya da silinmiş mesajın 404 <c>chat.message_not_found</c>: boş metin bildirilmez.
/// </summary>
public sealed class ReportMessageHandler(IChatStore chat, ReportPlayerHandler reports)
{
    public async Task HandleAsync(ReportMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var message = await chat.FindVisibleAsync(command.MessageId, command.ActorId, cancellationToken);
        if (message is null or { IsDeleted: true })
        {
            throw MessageErrors.NotFound();
        }

        await reports.HandleAsync(
            new ReportPlayerCommand(command.ActorId, message.SenderId, command.Reason, command.Note, message.Text), cancellationToken);
    }
}

public sealed record BlockMessageSenderCommand(Guid ActorId, Guid MessageId);

/// <summary>Mesajı yazanı engelle; Id'si istemciye verilmediği için mesaj üzerinden. Mesaj silinmiş olsa da olur: yazan bellidir.</summary>
public sealed class BlockMessageSenderHandler(IChatStore chat, BlockPlayerHandler blocks)
{
    public async Task HandleAsync(BlockMessageSenderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var message = await chat.FindVisibleAsync(command.MessageId, command.ActorId, cancellationToken) ?? throw MessageErrors.NotFound();
        await blocks.HandleAsync(new BlockPlayerCommand(command.ActorId, message.SenderId), cancellationToken);
    }
}

public sealed record DeleteMessageCommand(Guid ActorId, Guid MessageId);

/// <summary>
/// Kendi mesajımı sil (Dilim 33, Karar 41): istediğim zaman, yazması kapanmış maç sohbetinde de. Metin veritabanından gider, yerinde
/// "Bu mesaj silindi" kalır; satır durduğu için silmek dakikada 20 sınırını sıfırlamaz. Bildirilmişse bildirimdeki kopya kalır. Başkasının
/// ya da artık göremediğim sohbetin mesajı 404 <c>chat.message_not_found</c>. Tekrar çağrılabilir.
/// </summary>
public sealed class DeleteMessageHandler(IChatStore chat, TimeProvider timeProvider, ChatAnnouncer announcer)
{
    public async Task HandleAsync(DeleteMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var place = await chat.DeleteMineAsync(command.MessageId, command.ActorId, timeProvider.GetUtcNow(), cancellationToken)
            ?? throw MessageErrors.NotFound();
        if (place.MatchId is { } matchId)
        {
            await announcer.MatchChangedAsync(matchId, command.ActorId, ChatChange.Deleted, command.MessageId);
        }
        else if (place.RecipientId is { } friendId)
        {
            await announcer.DirectChangedAsync(command.ActorId, friendId, ChatChange.Deleted, command.MessageId);
        }
    }
}

public static class MessageErrors
{
    public static DomainException NotFound() => DomainException.NotFound("chat.message_not_found", "No message was found.");
}

/// <summary>Saklama süresi dolan mesajlar (KVKK envanteri): maçtan 30 gün, birebirde gönderildikten 90 gün sonra. Temizlik turunda.</summary>
public sealed class CleanUpChatHandler(IChatStore chat, TimeProvider timeProvider)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return chat.DeleteExpiredAsync(now - ChatPolicy.MatchRetention, now - ChatPolicy.DirectRetention, cancellationToken);
    }
}
