using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

public class PlayerProfileConfiguration : IEntityTypeConfiguration<PlayerProfile>
{
    public void Configure(EntityTypeBuilder<PlayerProfile> builder)
    {
        builder.ToTable("PlayerProfiles", table => table.HasCheckConstraint(
            // Forma (Dilim 29): renk ve numara birlikte dolu ya da boş.
            "CK_PlayerProfiles_Jersey", "(\"JerseyColor\" IS NULL) = (\"JerseyNumber\" IS NULL)"));

        // PK, convention'ın aradığı "Id" / "PlayerProfileId" adlarından biri değil; açıkça belirtilir.
        builder.HasKey(p => p.UserId);

        // 1:1, ortak PK: profilin PK'sı aynı zamanda ApplicationUser'a FK.
        // HasForeignKey<PlayerProfile>: FK'yi taşıyan (bağımlı) taraf profil; yanlış tip yazılırsa FK AspNetUsers'a kurulur.
        builder.HasOne<ApplicationUser>()
               .WithOne()
               .HasForeignKey<PlayerProfile>(p => p.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // Oyuncu kodu (Dilim 10): sabit 8 karakter, benzersiz. Kodla arama bu index'i kullanır (tam eşleşme, liste yok).
        builder.Property(p => p.Code).HasMaxLength(Halisaha.Domain.Rules.PlayerCodes.Length).IsFixedLength();
        builder.HasIndex(p => p.Code).IsUnique().HasDatabaseName("IX_PlayerProfiles_Code");

        // Profil soruları (N22-5): ham cevaplar profile ait satırlar. Anahtar (UserId, Question): bir soruya tek cevap.
        // Owned: profille birlikte yüklenir (Include gerekmez), profille birlikte silinir.
        builder.OwnsMany(p => p.AssessmentAnswers, answers =>
        {
            answers.ToTable("PlayerAssessmentAnswers");
            answers.WithOwner().HasForeignKey("UserId");
            answers.HasKey("UserId", nameof(AssessmentAnswer.Question));
            answers.Property(a => a.Question).ValueGeneratedNever();
        });
        builder.Navigation(p => p.AssessmentAnswers).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne(p => p.PreferredDistrict)
               .WithMany()
               .HasForeignKey(p => p.PreferredDistrictId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
