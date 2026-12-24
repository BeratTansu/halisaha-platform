using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

public class MatchParticipationConfiguration : IEntityTypeConfiguration<MatchParticipation>
{
    public void Configure(EntityTypeBuilder<MatchParticipation> builder)
    {
        // Dilim 30: gol ve asist birlikte dolu ya da boş; onay beyan olmadan olamaz.
        builder.ToTable("MatchParticipations", table =>
        {
            table.HasCheckConstraint("CK_MatchParticipations_Declared", "(\"DeclaredGoals\" IS NULL) = (\"DeclaredAssists\" IS NULL)");
            table.HasCheckConstraint(
                "CK_MatchParticipations_Approved",
                "(\"ApprovedGoals\" IS NULL) = (\"ApprovedAssists\" IS NULL) AND (\"ApprovedGoals\" IS NULL OR \"DeclaredGoals\" IS NOT NULL)");
        });
        builder.Ignore(p => p.Declared);
        builder.Ignore(p => p.Approved);
        builder.Ignore(p => p.IsAwaitingApproval);

        // Id domain'de üretilir. Bu ayar olmazsa EF, yüklenmiş maça eklenen yeni katılımın dolu key'ini
        // "var olan kayıt" sayıp Modified işaretler; SaveChanges olmayan satıra UPDATE dener ve
        // DbUpdateConcurrencyException fırlatır (EF Core 10.0.14'te ölçüldü; MatchRosterPersistenceTests yakalar).
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.HasOne<PlayerProfile>()
               .WithMany()
               .HasForeignKey(p => p.PlayerId)
               .OnDelete(DeleteBehavior.Restrict);

        // Yedek savunma: asıl koruma maç kilidi + domain'deki IsParticipant kontrolü.
        // Çeviri sözlüğünde bilerek yok; tetiklenirse kilit protokolünde bug var demektir (500).
        builder.HasIndex(p => new { p.MatchId, p.PlayerId })
               .IsUnique()
               .HasDatabaseName("IX_MatchParticipations_MatchId_PlayerId");
    }
}