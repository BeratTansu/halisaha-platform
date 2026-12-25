using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>
/// Kullanıcı satırına tek UPDATE komutuyla yazar (Dilim 17): kullanıcı yüklenmez, change tracker'a girmez. Açık bir
/// transaction varsa onun içinde çalışır (EF komutu context'in transaction'ına bağlar).
/// </summary>
internal sealed class AccountStore(HalisahaDbContext context) : IAccountStore
{
    public async Task<bool> UpdateNameAsync(Guid userId, string firstName, string lastName, CancellationToken cancellationToken)
    {
        var rows = await context.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.FirstName, firstName)
                    .SetProperty(u => u.LastName, lastName),
                cancellationToken);

        return rows == 1;
    }

    public async Task<bool> AnonymizeAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Tekil ve teslim edilemez (.invalid, RFC 2606): EmailIndex tekil kalır, aynı gerçek e-posta yeniden kayıt olabilir.
        var email = $"deleted-{userId:N}@invalid";
        var rows = await context.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(u => u.FirstName, AnonymousFirstName)
                    .SetProperty(u => u.LastName, string.Empty)
                    .SetProperty(u => u.Email, email)
                    .SetProperty(u => u.NormalizedEmail, email.ToUpperInvariant())
                    .SetProperty(u => u.EmailConfirmed, false)
                    .SetProperty(u => u.PhoneNumber, (string?)null)
                    .SetProperty(u => u.PhoneNumberConfirmed, false)
                    .SetProperty(u => u.ShowPhoneOnRoster, false)
                    .SetProperty(u => u.PasswordHash, (string?)null)
                    .SetProperty(u => u.SecurityStamp, Guid.NewGuid().ToString("N"))
                    .SetProperty(u => u.ConcurrencyStamp, Guid.NewGuid().ToString())
                    .SetProperty(u => u.LockoutEnabled, true)
                    .SetProperty(u => u.LockoutEnd, DateTimeOffset.MaxValue)
                    .SetProperty(u => u.AccessFailedCount, 0),
                cancellationToken);

        if (rows != 1)
        {
            return false;
        }

        // G5 (Dilim 17): organizatörün +1'lere yazdığı adlar da gider (onun girdiği üçüncü kişi verisi); +1'ler ve yerleri kalır.
        await context.MatchGuests
            .Where(g => context.Matches.Any(m => m.Id == g.MatchId && m.OrganizerUserId == userId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(g => g.DisplayName, (string?)null), cancellationToken);

        // Dilim 21: ona gösterilecek bildirimlerin artık okuyucusu yok (veri envanteri: alıcı yaşadıkça). Aktörü olduğu
        // bildirimler başkalarınındır, kalır; adı yukarıda anonimleşti, okuyan kendiliğinden "Silinmiş oyuncu" görür.
        await context.Notifications
            .Where(n => n.RecipientUserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        // Dilim 22: verdiği MVP oyları (oy verenin değerlendirmesi). Açıklanmış sonuç maçın olayıdır, kalır; oylama sürüyorsa bu
        // oy artık sayılmaz (zaten "geldi" sayılan bir oy veren yok).
        await context.MvpVotes
            .Where(v => v.VoterId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        // Dilim 26 (KVKK envanteri): arkadaşlıklar, iki yöndeki istekler, davet bağlantısı ve iki yöndeki engeller kişiyle gider.
        // Silinmiş hesabın arkadaşı, isteği ya da engeli olmaz; başkalarının listesinde "Silinmiş oyuncu" görünmez.
        await context.Friendships
            .Where(f => f.UserAId == userId || f.UserBId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await context.FriendRequests
            .Where(r => r.SenderId == userId || r.RecipientId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await context.FriendLinks
            .Where(l => l.OwnerId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await context.UserBlocks
            .Where(b => b.BlockerId == userId || b.BlockedId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        // Dilim 27 (KVKK envanteri): müsaitlik kişiyle gider; havuzda "Silinmiş oyuncu" görünmez.
        await context.PlayerAvailabilities
            .Where(a => a.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        // Dilim 32 (KVKK envanteri): yazdığı ve aldığı mesajlar iki tarafta da gider; maç sohbetinde yazdıkları da.
        await context.ChatMessages
            .Where(m => m.SenderId == userId || m.RecipientId == userId)
            .ExecuteDeleteAsync(cancellationToken);
        await context.ChatDeliveries.Where(d => d.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await context.MatchChatReads
            .Where(r => r.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);

        // Karar 42 (KVKK envanteri): cevapları, iki yöndeki takım davetleri, takım başvuruları ve "çıkarıldı" kayıtları. Açık takımlardaki üyeliğini Squad.Depart
        // kaldırdı; kapanmış takımların satırında kalan üyelik de gider. Takım bildirimi kalır, kimin yaptığı gider.
        await context.SquadAnswers.Where(a => a.PlayerId == userId).ExecuteDeleteAsync(cancellationToken);
        await context.SquadInvitations.Where(i => i.PlayerId == userId || i.InvitedById == userId).ExecuteDeleteAsync(cancellationToken);
        await context.SquadApplications.Where(x => x.PlayerId == userId).ExecuteDeleteAsync(cancellationToken);
        await context.Set<SquadRemoval>().Where(r => r.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await context.Set<SquadMember>()
            .Where(m => m.UserId == userId && context.Squads.Any(s => s.Id == m.SquadId && s.ClosedAt != null))
            .ExecuteDeleteAsync(cancellationToken);
        await context.SquadReports
            .Where(r => r.ReporterId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.ReporterId, (Guid?)null), cancellationToken);

        // Dilim 37: Google bağı da gider; yoksa aynı Google hesabı silinmiş hesaba yeniden girerdi.
        await context.UserLogins.Where(l => l.UserId == userId).ExecuteDeleteAsync(cancellationToken);

        // Dilim 36c: bekleyen önerisi gider (haber verilecek kimse yok); karar verilmişinden kimin önerdiği ve notu gider.
        await context.VenueSuggestions
            .Where(s => s.SuggestedById == userId && s.Status == Domain.Enums.VenueSuggestionStatus.Pending)
            .ExecuteDeleteAsync(cancellationToken);
        await context.VenueSuggestions
            .Where(s => s.SuggestedById == userId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(s => s.SuggestedById, (Guid?)null).SetProperty(s => s.Note, (string?)null), cancellationToken);

        // Bildirimler (A8, KVKK envanteri): yaptığı bildirim kalır ama kimin yaptığı gider; hakkındaki bildirim admin için 180 gün
        // saklama süresine kadar kalır (bildirilen hesabını silerek kaydı silemez).
        await context.Reports
            .Where(r => r.ReporterId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(r => r.ReporterId, (Guid?)null), cancellationToken);

        return true;
    }

    /// <summary>Silinmiş hesabın görünen adı: soyadı boş olduğu için kısa ad (ShortName) da bu olur.</summary>
    public const string AnonymousFirstName = "Silinmiş oyuncu";
}
