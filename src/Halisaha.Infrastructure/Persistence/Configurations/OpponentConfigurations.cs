using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

// Karar 42, Paket 2: rakip ilanı, teklif ve iki maçın bağı.

public class SquadAdConfiguration : IEntityTypeConfiguration<SquadAd>
{
    public void Configure(EntityTypeBuilder<SquadAd> builder)
    {
        builder.ToTable("SquadAds");
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.HasOne<Squad>().WithMany().HasForeignKey(a => a.SquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<District>().WithMany().HasForeignKey(a => a.DistrictId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.SquadId, "IX_SquadAds_SquadId");
        builder.HasIndex(a => a.ExpiresAt, "IX_SquadAds_ExpiresAt_Open").HasFilter("\"ClosedAt\" IS NULL");
    }
}

public class SquadOfferConfiguration : IEntityTypeConfiguration<SquadOffer>
{
    public void Configure(EntityTypeBuilder<SquadOffer> builder)
    {
        builder.ToTable("SquadOffers");
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Ignore(o => o.Terms);
        builder.Ignore(o => o.IsDirect);
        builder.HasOne<Squad>().WithMany().HasForeignKey(o => o.FromSquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Squad>().WithMany().HasForeignKey(o => o.ToSquadId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(o => o.SentById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SquadAd>().WithMany().HasForeignKey(o => o.AdId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Match>().WithMany().HasForeignKey(o => o.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Venue>().WithMany().HasForeignKey(o => o.VenueId).OnDelete(DeleteBehavior.Restrict);

        // Kural "iki yönden birinde bekleyen yok"; takım kilitleri korur. Index aynı yöndeki çifti burada da durdurur; süresi geçmiş Pending'i
        // gönderim öncesi repository kapatır.
        builder.HasIndex(o => new { o.FromSquadId, o.ToSquadId }, "IX_SquadOffers_FromSquadId_ToSquadId_Pending")
               .IsUnique()
               .HasFilter($"\"Status\" = {(int)SquadOfferStatus.Pending}");
        builder.HasIndex(o => o.ToSquadId, "IX_SquadOffers_ToSquadId");
        builder.HasIndex(o => o.CreatedAt, "IX_SquadOffers_CreatedAt");
    }
}

public class MatchPairingConfiguration : IEntityTypeConfiguration<MatchPairing>
{
    public void Configure(EntityTypeBuilder<MatchPairing> builder)
    {
        builder.ToTable("MatchPairings", table =>
        {
            table.HasCheckConstraint("CK_MatchPairings_Score", "(\"ScoreA\" IS NULL) = (\"ScoreB\" IS NULL) AND (\"ScoreA\" IS NULL) = (\"ScoreBy\" IS NULL)");
            table.HasCheckConstraint("CK_MatchPairings_Change", "(\"ChangeBy\" IS NULL) = (\"ChangeStartsAt\" IS NULL) AND (\"ChangeBy\" IS NULL) = (\"ChangeVenueId\" IS NULL)");
        });
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Ignore(p => p.HasPendingScore);
        builder.Ignore(p => p.ScoreDeadline);
        builder.HasMany(p => p.Matches).WithOne(m => m.Pairing).HasForeignKey(m => m.PairingId).OnDelete(DeleteBehavior.SetNull);
        builder.Navigation(p => p.Matches).HasField("_matches").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne<Venue>().WithMany().HasForeignKey(p => p.ChangeVenueId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => p.ScoreProposedAt, "IX_MatchPairings_ScoreProposedAt_Pending").HasFilter("\"ScoreBy\" IS NOT NULL AND \"ScoreAgreedAt\" IS NULL");
    }
}
