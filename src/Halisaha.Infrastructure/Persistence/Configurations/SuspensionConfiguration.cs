using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>
/// Askı kayıtları (Dilim 26 Parti 2). Dayanak bildirimler <c>uuid[]</c> kolonu: kayıt bir geçmiş fotoğrafı, bildirim satırına FK değil
/// (bildirimin saklama temizliği bu diziyi okuyup askı kaydı yaşadıkça bildirimi tutar). Kişi başına bir açık kayıt: kısmi tekil indeks.
/// </summary>
public class SuspensionConfiguration : IEntityTypeConfiguration<Suspension>
{
    public void Configure(EntityTypeBuilder<Suspension> builder)
    {
        builder.ToTable("Suspensions");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Note).HasMaxLength(SuspensionPolicy.MaxNoteLength).IsRequired();
        builder.Property(s => s.ReportIds).IsRequired();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.SuspendedById).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.LiftedById).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(s => s.UserId, "IX_Suspensions_UserId_Active")
               .IsUnique()
               .HasFilter("\"LiftedAt\" IS NULL");
        // Askıdakiler listesi (yeniden eskiye) ve saklama temizliği (kaldırılma anına göre).
        builder.HasIndex(s => s.SuspendedAt, "IX_Suspensions_SuspendedAt");
        builder.HasIndex(s => s.LiftedAt, "IX_Suspensions_LiftedAt");
    }
}
