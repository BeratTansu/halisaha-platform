using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>
/// Bildirimler (Dilim 26, A8). Bildiren hesabını silince boşalır (SetNull; asıl iş AccountStore'da, kullanıcı satırı silinmez).
/// Bir kişinin aynı kişiye bir açık (incelenmemiş) bildirimi: eşzamanlı ikinci 23505 → report.already_open.
/// </summary>
public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        builder.ToTable("Reports");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Note).HasMaxLength(ReportPolicy.MaxNoteLength);
        builder.Property(r => r.MessageText).HasMaxLength(ChatPolicy.MaxLength);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ReportedId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ReviewedById).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(r => new { r.ReporterId, r.ReportedId }, "IX_Reports_ReporterId_ReportedId_Open")
               .IsUnique()
               .HasFilter("\"ReviewedAt\" IS NULL");
        // Admin listesi (yeniden eskiye) ve temizlik (şu tarihten eski).
        builder.HasIndex(r => r.CreatedAt, "IX_Reports_CreatedAt");
    }
}
