using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>
/// Bildirimler (Dilim 21). Satırı yalnızca <see cref="HalisahaDbContext"/> yazar: maçın topladığı bildirimleri aynı
/// SaveChanges'ta. Okunduğunda <c>ReadAt</c> dolar; 30 günden eskisi silinir (21-6 A).
/// </summary>
public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");

        builder.Property(n => n.Id).ValueGeneratedNever();

        // Alıcının satırları onunla gider. Kullanıcı satırı hiç silinmez (hesap silme anonimleştirir); bu yüzden hesap
        // silme bu satırları ayrıca siler (AccountStore). Cascade yalnızca ileride gerçek silme olursa diye.
        builder.HasOne<ApplicationUser>()
               .WithMany()
               .HasForeignKey(n => n.RecipientUserId)
               .OnDelete(DeleteBehavior.Cascade);

        // Aktörün adı her okumada kullanıcı tablosundan gelir: silinmiş aktör kendiliğinden anonim görünür (21-2 A2).
        builder.HasOne<ApplicationUser>()
               .WithMany()
               .HasForeignKey(n => n.ActorUserId)
               .OnDelete(DeleteBehavior.Restrict);

        // Maçlar silinmez (istek geçmişi gibi); silinmeye çalışılırsa reddedilsin.
        builder.HasOne<Match>()
               .WithMany()
               .HasForeignKey(n => n.MatchId)
               .OnDelete(DeleteBehavior.Restrict);

        // Karar 42: takım olayları; takım satırı silinmez.
        builder.HasOne<Squad>()
               .WithMany()
               .HasForeignKey(n => n.SquadId)
               .OnDelete(DeleteBehavior.Restrict);

        // Liste, sayı ve "okundu" hep "bu kişinin, şu tarihten yeni" diye sorar.
        builder.HasIndex(n => new { n.RecipientUserId, n.CreatedAt }, "IX_Notifications_RecipientUserId_CreatedAt");

        // Temizlik "şu tarihten eski" diye sorar (alıcıdan bağımsız).
        builder.HasIndex(n => n.CreatedAt, "IX_Notifications_CreatedAt");
    }
}
