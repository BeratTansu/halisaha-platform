using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

// Karar 42: kalıcı takım. Takım satırı silinmez, kapanır (oynanmış maçlar ona bağlı); kişiye ait satırları AccountStore temizler.

public class SquadConfiguration : IEntityTypeConfiguration<Squad>
{
    public void Configure(EntityTypeBuilder<Squad> builder)
    {
        builder.ToTable("Squads");
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Name).HasMaxLength(Squad.MaxNameLength);
        builder.HasOne<District>().WithMany().HasForeignKey(s => s.DistrictId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.OfferCode, "IX_Squads_OfferCode").IsUnique();
        builder.HasMany(s => s.Members).WithOne().HasForeignKey(m => m.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Removals).WithOne().HasForeignKey(r => r.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Members).HasField("_members").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(s => s.Removals).HasField("_removals").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>
/// Üyelik. "Takım başına bir kaptan" için unique index yok: devirde iki satır aynı kayıtta değişir, index ilk UPDATE'te takılırdı. Bunu
/// takım satırının kilidi ve <see cref="Squad"/> korur.
/// </summary>
public class SquadMemberConfiguration : IEntityTypeConfiguration<SquadMember>
{
    public void Configure(EntityTypeBuilder<SquadMember> builder)
    {
        builder.ToTable("SquadMembers");
        builder.HasKey(m => new { m.SquadId, m.UserId }).HasName("PK_SquadMembers");
        builder.Property(m => m.SquadId).ValueGeneratedNever();
        builder.Property(m => m.UserId).ValueGeneratedNever();
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => m.UserId, "IX_SquadMembers_UserId");
    }
}

public class SquadRemovalConfiguration : IEntityTypeConfiguration<SquadRemoval>
{
    public void Configure(EntityTypeBuilder<SquadRemoval> builder)
    {
        builder.ToTable("SquadRemovals");
        builder.HasKey(r => new { r.SquadId, r.UserId }).HasName("PK_SquadRemovals");
        builder.Property(r => r.SquadId).ValueGeneratedNever();
        builder.Property(r => r.UserId).ValueGeneratedNever();
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SquadLinkConfiguration : IEntityTypeConfiguration<SquadLink>
{
    public void Configure(EntityTypeBuilder<SquadLink> builder)
    {
        builder.ToTable("SquadLinks");
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasOne<Squad>().WithMany().HasForeignKey(l => l.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => l.SquadId, "IX_SquadLinks_SquadId_Active").IsUnique().HasFilter("\"RevokedAt\" IS NULL");
    }
}

public class SquadInvitationConfiguration : IEntityTypeConfiguration<SquadInvitation>
{
    public void Configure(EntityTypeBuilder<SquadInvitation> builder)
    {
        builder.ToTable("SquadInvitations");
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.HasOne<Squad>().WithMany().HasForeignKey(i => i.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(i => i.PlayerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(i => i.InvitedById).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(i => new { i.SquadId, i.PlayerId }, "IX_SquadInvitations_SquadId_PlayerId_Pending")
               .IsUnique()
               .HasFilter($"\"Status\" = {(int)SquadInvitationStatus.Pending}");
        builder.HasIndex(i => i.PlayerId, "IX_SquadInvitations_PlayerId");
    }
}

public class SquadApplicationConfiguration : IEntityTypeConfiguration<SquadApplication>
{
    public void Configure(EntityTypeBuilder<SquadApplication> builder)
    {
        builder.ToTable("SquadApplications");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasOne<Squad>().WithMany().HasForeignKey(a => a.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(a => a.PlayerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => new { a.SquadId, a.PlayerId }, "IX_SquadApplications_SquadId_PlayerId_Pending")
               .IsUnique()
               .HasFilter($"\"Status\" = {(int)SquadApplicationStatus.Pending}");
        builder.HasIndex(a => a.PlayerId, "IX_SquadApplications_PlayerId");
    }
}

public class SquadAnswerConfiguration : IEntityTypeConfiguration<SquadAnswer>
{
    public void Configure(EntityTypeBuilder<SquadAnswer> builder)
    {
        builder.ToTable("SquadAnswers");
        builder.HasKey(a => new { a.MatchId, a.PlayerId }).HasName("PK_SquadAnswers");
        builder.HasOne<Match>().WithMany().HasForeignKey(a => a.MatchId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(a => a.PlayerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.PlayerId, "IX_SquadAnswers_PlayerId");
    }
}

public class SquadReportConfiguration : IEntityTypeConfiguration<SquadReport>
{
    public void Configure(EntityTypeBuilder<SquadReport> builder)
    {
        builder.ToTable("SquadReports");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.SquadName).HasMaxLength(Squad.MaxNameLength);
        builder.Property(r => r.Note).HasMaxLength(ReportPolicy.MaxNoteLength);
        builder.HasOne<Squad>().WithMany().HasForeignKey(r => r.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(r => new { r.ReporterId, r.SquadId }, "IX_SquadReports_ReporterId_SquadId_Open")
               .IsUnique()
               .HasFilter("\"ReviewedAt\" IS NULL");
        builder.HasIndex(r => r.CreatedAt, "IX_SquadReports_CreatedAt");
    }
}
