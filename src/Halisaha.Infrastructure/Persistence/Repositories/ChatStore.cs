using System.Linq.Expressions;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Chat;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IChatStore"/>
internal sealed class ChatStore(HalisahaDbContext context) : IChatStore
{
    public Task<MatchChatFacts?> GetMatchAsync(Guid matchId, Guid userId, CancellationToken cancellationToken) =>
        context.Matches
            .Where(m => m.Id == matchId)
            .Select(m => new MatchChatFacts(m.StartsAt, m.Venue!.Name, m.Participations.Any(p => p.PlayerId == userId)))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<ChatFriend?> GetFriendAsync(Guid userId, Guid friendId, CancellationToken cancellationToken) =>
        (from profile in ActiveFriends(userId)
         join user in context.Users on profile.UserId equals user.Id
         where profile.UserId == friendId
         select new ChatFriend(
             user.ShortName,
             profile.JerseyColor != null && profile.JerseyNumber != null
                 ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                 : null))
        .SingleOrDefaultAsync(cancellationToken);

    public void Add(ChatMessage message) => context.ChatMessages.Add(message);

    public Task<int> CountSentSinceAsync(Guid senderId, DateTimeOffset since, CancellationToken cancellationToken) =>
        context.ChatMessages.CountAsync(m => m.SenderId == senderId && m.SentAt > since, cancellationToken);

    public async Task<IReadOnlyList<ChatMessageRow>> ListMatchAsync(
        Guid matchId, Guid viewerId, DateTimeOffset? before, int take, CancellationToken cancellationToken) =>
        await Rows(InMyMatches(viewerId).Where(m => m.MatchId == matchId), viewerId, before).Take(take).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ChatMessageRow>> ListDirectAsync(
        Guid viewerId, Guid friendId, DateTimeOffset? before, int take, CancellationToken cancellationToken) =>
        await Rows(WithFriends(viewerId).Where(m => m.SenderId == friendId || m.RecipientId == friendId), viewerId, before)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListMatchAudienceAsync(Guid matchId, Guid actorId, CancellationToken cancellationToken) =>
        await context.Set<MatchParticipation>()
            .Where(p => p.MatchId == matchId
                && context.ActivePlayerProfiles.Any(x => x.UserId == p.PlayerId)
                && !context.UserBlocks.Any(b => (b.BlockerId == actorId && b.BlockedId == p.PlayerId) || (b.BlockedId == actorId && b.BlockerId == p.PlayerId)))
            .Select(p => p.PlayerId)
            .ToListAsync(cancellationToken);

    // Tek komutta upsert: iki sekme aynı anda okusa da satır bir kez oluşur, an geri gitmez.
    public async Task<IReadOnlyList<Guid>> MarkMatchReadAsync(Guid matchId, Guid userId, DateTimeOffset upTo, CancellationToken cancellationToken)
    {
        // Yazmadan önce sorulur: yeni görülen, önceki okuma anından sonraki mesajlardır. "Görüldü" kuralı Rows'takiyle aynı.
        var seen = await InMyMatches(userId)
            .Where(m => m.MatchId == matchId && m.SenderId != userId && m.DeletedAt == null && m.SentAt <= upTo
                && !context.MatchChatReads.Any(r => r.MatchId == matchId && r.UserId == userId && r.ReadUpTo >= m.SentAt)
                && context.Set<MatchParticipation>().Any(p => p.MatchId == matchId && p.PlayerId == m.SenderId))
            .Where(BothReceiptsOn(userId))
            .Select(m => m.SenderId)
            .Distinct()
            .ToListAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "MatchChatReads" ("MatchId", "UserId", "ReadUpTo") VALUES ({matchId}, {userId}, {upTo})
            ON CONFLICT ("MatchId", "UserId") DO UPDATE SET "ReadUpTo" = GREATEST("MatchChatReads"."ReadUpTo", EXCLUDED."ReadUpTo")
            """,
            cancellationToken);
        return seen;
    }

    public async Task<IReadOnlyList<DeliveredThread>> MarkDeliveredAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Yazmadan önce sorulur: yeni ulaşan, önceki andan sonrakilerdir.
        var previous = await context.ChatDeliveries.Where(d => d.UserId == userId).Select(d => (DateTimeOffset?)d.UpTo)
            .SingleOrDefaultAsync(cancellationToken);
        var delivered = await InMyMatches(userId)
            .Where(m => context.Set<MatchParticipation>().Any(p => p.MatchId == m.MatchId && p.PlayerId == m.SenderId))
            .Union(WithFriends(userId))
            .Where(m => m.SenderId != userId && m.DeletedAt == null && m.SentAt <= now && (previous == null || m.SentAt > previous))
            .Select(m => new { m.MatchId, m.SenderId })
            .Distinct()
            .ToListAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "ChatDeliveries" ("UserId", "UpTo") VALUES ({userId}, {now})
            ON CONFLICT ("UserId") DO UPDATE SET "UpTo" = GREATEST("ChatDeliveries"."UpTo", EXCLUDED."UpTo")
            """,
            cancellationToken);
        return [.. delivered.Select(d => new DeliveredThread(d.MatchId, d.SenderId))];
    }

    public async Task<bool> MarkDirectReadAsync(Guid userId, Guid friendId, DateTimeOffset upTo, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var seen = await WithFriends(userId)
            .Where(m => m.RecipientId == userId && m.SenderId == friendId && m.ReadAt == null && m.DeletedAt == null && m.SentAt <= upTo)
            .Where(BothReceiptsOn(userId))
            .AnyAsync(cancellationToken);
        await context.ChatMessages
            .Where(m => m.RecipientId == userId && m.SenderId == friendId && m.ReadAt == null && m.SentAt <= upTo)
            .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.ReadAt, now), cancellationToken);
        return seen;
    }

    /// <summary>
    /// Mesaj gönderildiğinde yazanın da okuyanın da "görüldü"sü açık mıydı (Dilim 33). Kapalıysa yazana sinyal de gitmez: ekranda
    /// görünmeyen bilgi, bağlantıyı izleyene de sızmasın.
    /// </summary>
    private Expression<Func<ChatMessage, bool>> BothReceiptsOn(Guid readerId) => m =>
        context.PlayerProfiles.Count(p => (p.UserId == readerId || p.UserId == m.SenderId)
            && p.ReadReceipts && (p.ReadReceiptsSince == null || p.ReadReceiptsSince <= m.SentAt)) == 2;

    public async Task<IReadOnlyList<ConversationRow>> ListConversationsAsync(
        Guid userId, DateTimeOffset matchesAfter, CancellationToken cancellationToken)
    {
        var visible = InMyMatches(userId);
        var matches = await (from match in context.Matches
                             where match.StartsAt > matchesAfter && match.Participations.Any(p => p.PlayerId == userId)
                             let last = visible.Where(m => m.MatchId == match.Id).OrderByDescending(m => m.SentAt).ThenBy(m => m.Id).FirstOrDefault()
                             where last != null
                             join sender in context.Users on last.SenderId equals sender.Id
                             select new ConversationRow(
                                 match.Id, null, match.Venue!.Name, match.StartsAt, last.Text, sender.ShortName, last.SenderId == userId, last.SentAt,
                                 UnreadInMatches(userId, matchesAfter).Count(m => m.MatchId == match.Id))
                             {
                                 LastIsDeleted = last.DeletedAt != null,
                             })
            .ToListAsync(cancellationToken);

        var direct = WithFriends(userId);
        var friends = await (from profile in ActiveFriends(userId)
                             join friend in context.Users on profile.UserId equals friend.Id
                             let last = direct.Where(m => m.SenderId == profile.UserId || m.RecipientId == profile.UserId)
                                 .OrderByDescending(m => m.SentAt).ThenBy(m => m.Id).FirstOrDefault()
                             where last != null
                             select new ConversationRow(
                                 null, profile.UserId, friend.ShortName, null, last.Text, friend.ShortName, last.SenderId == userId, last.SentAt,
                                 direct.Count(m => m.SenderId == profile.UserId && m.ReadAt == null && m.DeletedAt == null))
                             {
                                 LastIsDeleted = last.DeletedAt != null,
                                 Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                                     ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                                     : null,
                             })
            .ToListAsync(cancellationToken);

        return [.. matches.Concat(friends).OrderByDescending(c => c.LastAt)];
    }

    public async Task<int> CountUnreadAsync(Guid userId, DateTimeOffset matchesAfter, CancellationToken cancellationToken) =>
        await UnreadInMatches(userId, matchesAfter).CountAsync(cancellationToken)
        + await WithFriends(userId).CountAsync(m => m.RecipientId == userId && m.ReadAt == null && m.DeletedAt == null, cancellationToken);

    // Tek UPDATE, izlenen varlık yok: aynı anda süresi dolup silinen satır hata değil "bulunamadı" olur.
    public async Task<MessagePlace?> DeleteMineAsync(Guid messageId, Guid senderId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var place = await InMyMatches(senderId).Union(WithFriends(senderId))
            .Where(m => m.Id == messageId && m.SenderId == senderId)
            .Select(m => new MessagePlace(m.MatchId, m.RecipientId))
            .SingleOrDefaultAsync(cancellationToken);
        if (place is not null)
        {
            await context.ChatMessages
                .Where(m => m.Id == messageId && m.SenderId == senderId && m.DeletedAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(m => m.Text, "").SetProperty(m => m.DeletedAt, now), cancellationToken);
        }

        return place;
    }

    public Task<VisibleMessage?> FindVisibleAsync(Guid messageId, Guid viewerId, CancellationToken cancellationToken) =>
        InMyMatches(viewerId).Union(WithFriends(viewerId))
            .Where(m => m.Id == messageId && m.SenderId != viewerId)
            .Select(m => new VisibleMessage(m.SenderId, m.Text, m.DeletedAt != null))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<int> DeleteExpiredAsync(DateTimeOffset matchStartedBefore, DateTimeOffset directSentBefore, CancellationToken cancellationToken)
    {
        var deleted = await context.ChatMessages
            .Where(m => (m.RecipientId != null && m.SentAt < directSentBefore)
                || (m.MatchId != null && context.Matches.Any(x => x.Id == m.MatchId && x.StartsAt < matchStartedBefore)))
            .ExecuteDeleteAsync(cancellationToken);
        await context.MatchChatReads
            .Where(r => context.Matches.Any(x => x.Id == r.MatchId && x.StartsAt < matchStartedBefore))
            .ExecuteDeleteAsync(cancellationToken);
        return deleted;
    }

    // ---- Kim neyi görür: her okuma bu iki kaynaktan birinden geçer. ----

    /// <summary>Şu an kadrosunda olduğum maçların mesajları; aramızda engel olanın yazdıkları (iki yönde) yok.</summary>
    private IQueryable<ChatMessage> InMyMatches(Guid userId) =>
        context.ChatMessages.AsNoTracking().Where(m => m.MatchId != null
            && context.Set<MatchParticipation>().Any(p => p.MatchId == m.MatchId && p.PlayerId == userId)
            && !context.UserBlocks.Any(b => (b.BlockerId == userId && b.BlockedId == m.SenderId) || (b.BlockedId == userId && b.BlockerId == m.SenderId)));

    /// <summary>Şu an arkadaşım olan etkin kişilerle mesajlar; arkadaşlık bitince (engel de bitirir) ikimizde de görünmez.</summary>
    private IQueryable<ChatMessage> WithFriends(Guid userId) =>
        context.ChatMessages.AsNoTracking().Where(m =>
            (m.RecipientId == userId && ActiveFriends(userId).Any(p => p.UserId == m.SenderId))
            || (m.SenderId == userId && m.RecipientId != null && ActiveFriends(userId).Any(p => p.UserId == m.RecipientId)));

    private IQueryable<PlayerProfile> ActiveFriends(Guid userId) =>
        context.ActivePlayerProfiles.Where(p => context.Friendships.Any(f =>
            (f.UserAId == userId && f.UserBId == p.UserId) || (f.UserBId == userId && f.UserAId == p.UserId)));

    /// <summary>
    /// Başkasının yazdığı, okuduğum andan sonraki mesajlar; hiç açmadıysam kadroya girdiğimden sonrakiler. Silinen sayılmaz: rozet, okunacak
    /// bir şey olmayan bir sohbete çağırmasın.
    /// </summary>
    private IQueryable<ChatMessage> UnreadInMatches(Guid userId, DateTimeOffset matchesAfter) =>
        InMyMatches(userId).Where(m => m.SenderId != userId && m.DeletedAt == null
            && context.Matches.Any(x => x.Id == m.MatchId && x.StartsAt > matchesAfter)
            && !context.MatchChatReads.Any(r => r.MatchId == m.MatchId && r.UserId == userId && r.ReadUpTo >= m.SentAt)
            && context.Set<MatchParticipation>().Any(p => p.MatchId == m.MatchId && p.PlayerId == userId && p.JoinedAt <= m.SentAt));

    /// <summary>
    /// "Görüldü" (Dilim 33) karşılıklıdır: gönderenin de okuyanın da ayarı, mesaj gönderildiğinde açık olmalı. Kadroda şu anki, etkin ve
    /// aramızda engel olmayan oyuncular sayılır. "Ulaştı" aynı kişilere bakar ama ayara bakmaz.
    /// </summary>
    private IQueryable<ChatMessageRow> Rows(IQueryable<ChatMessage> messages, Guid viewerId, DateTimeOffset? before) =>
        from message in messages
        where before == null || message.SentAt < before
        join sender in context.Users on message.SenderId equals sender.Id
        join profile in context.PlayerProfiles on message.SenderId equals profile.UserId
        orderby message.SentAt descending, message.Id
        select new ChatMessageRow(message.Id, sender.ShortName, message.SenderId == viewerId, message.Text, message.SentAt, message.DeletedAt != null)
        {
            Jersey = profile.JerseyColor != null && profile.JerseyNumber != null
                ? new JerseySummary(profile.JerseyColor.Value, profile.JerseyNumber.Value)
                : null,
            SeenBy = message.SenderId != viewerId || message.DeletedAt != null
                || !profile.ReadReceipts || (profile.ReadReceiptsSince != null && profile.ReadReceiptsSince > message.SentAt)
                ? null
                : message.MatchId != null
                    ? context.MatchChatReads.Count(r => r.MatchId == message.MatchId && r.UserId != viewerId && r.ReadUpTo >= message.SentAt
                        && context.Set<MatchParticipation>().Any(p => p.MatchId == r.MatchId && p.PlayerId == r.UserId)
                        && context.ActivePlayerProfiles.Any(p => p.UserId == r.UserId
                            && p.ReadReceipts && (p.ReadReceiptsSince == null || p.ReadReceiptsSince <= message.SentAt))
                        && !context.UserBlocks.Any(b => (b.BlockerId == viewerId && b.BlockedId == r.UserId) || (b.BlockedId == viewerId && b.BlockerId == r.UserId)))
                    : context.PlayerProfiles.Count(p => p.UserId == message.RecipientId && message.ReadAt != null
                        && p.ReadReceipts && (p.ReadReceiptsSince == null || p.ReadReceiptsSince <= message.SentAt)),
            IsDelivered = message.SenderId != viewerId || message.DeletedAt != null
                ? null
                : message.MatchId != null
                    ? context.ChatDeliveries.Any(d => d.UserId != viewerId && d.UpTo >= message.SentAt
                        && context.Set<MatchParticipation>().Any(p => p.MatchId == message.MatchId && p.PlayerId == d.UserId)
                        && context.ActivePlayerProfiles.Any(p => p.UserId == d.UserId)
                        && !context.UserBlocks.Any(b => (b.BlockerId == viewerId && b.BlockedId == d.UserId) || (b.BlockedId == viewerId && b.BlockerId == d.UserId)))
                    : context.ChatDeliveries.Any(d => d.UserId == message.RecipientId && d.UpTo >= message.SentAt),
        };
}
