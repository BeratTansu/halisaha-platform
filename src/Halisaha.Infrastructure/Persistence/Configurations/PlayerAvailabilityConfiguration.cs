using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>
/// Müsaitlik (Dilim 27): kişi başına tek satır, anahtar kullanıcının Id'si. Günler, dilimler ve pozisyonlar bayrak (tek sayı);
/// ilçeler <c>integer[]</c> (en çok 3, il denetimi yazarken yapılır; ilçeler seed verisi, silinmez). Kullanıcı satırı silinirse
/// gider; hesap silme kullanıcıyı silmez, anonimleştirir: satırı <c>AccountStore</c> siler.
/// </summary>
public class PlayerAvailabilityConfiguration : IEntityTypeConfiguration<PlayerAvailability>
{
    public void Configure(EntityTypeBuilder<PlayerAvailability> builder)
    {
        builder.ToTable("PlayerAvailabilities");
        builder.HasKey(a => a.UserId);
        builder.Property(a => a.UserId).ValueGeneratedNever();
        builder.Property(a => a.DistrictIds).IsRequired();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        // Havuz sorgusu ve temizlik süreye göre okur.
        builder.HasIndex(a => a.ExpiresAt, "IX_PlayerAvailabilities_ExpiresAt");
    }
}
