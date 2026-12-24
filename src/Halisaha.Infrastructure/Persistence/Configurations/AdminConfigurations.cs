using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>İşlem kaydı (Dilim 36b): yalnızca eklenir. Kullanıcı ve saha satırları silinmez; silinmeye çalışılırsa kayıt engeller.</summary>
public class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("AdminActions");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Detail).HasMaxLength(VenueSuggestion.MaxNameLength);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.AdminId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Venue).WithMany().HasForeignKey(a => a.VenueId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.CreatedAt, "IX_AdminActions_CreatedAt");
    }
}

/// <summary>Saha önerileri (Dilim 36c). Öneren hesabını silince boşalır (asıl iş AccountStore'da).</summary>
public class VenueSuggestionConfiguration : IEntityTypeConfiguration<VenueSuggestion>
{
    public void Configure(EntityTypeBuilder<VenueSuggestion> builder)
    {
        builder.ToTable("VenueSuggestions");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(VenueSuggestion.MaxNameLength).IsRequired();
        builder.Property(s => s.Note).HasMaxLength(VenueSuggestion.MaxNoteLength);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.SuggestedById).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(s => s.District).WithMany().HasForeignKey(s => s.DistrictId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(s => s.Venue).WithMany().HasForeignKey(s => s.VenueId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.Status, s.CreatedAt }, "IX_VenueSuggestions_Status_CreatedAt");
    }
}
