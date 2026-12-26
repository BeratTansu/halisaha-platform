using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>Oturum ailesi (Dilim 11). Kullanıcı silinirse oturumları da gider (KVKK: hesap silme).</summary>
internal sealed class RefreshTokenFamilyConfiguration : IEntityTypeConfiguration<RefreshTokenFamily>
{
    public void Configure(EntityTypeBuilder<RefreshTokenFamily> builder)
    {
        builder.ToTable("RefreshTokenFamilies");

        // Id sınıfın içinde üretilir (Guid.NewGuid).
        builder.Property(f => f.Id).ValueGeneratedNever();

        builder.HasOne<ApplicationUser>()
               .WithMany()
               .HasForeignKey(f => f.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // Hesaplanan değer, kolon değil.
        builder.Ignore(f => f.IsRevoked);
    }
}

/// <summary>Bir ailenin token'ları (Dilim 11). Düz değer yok, yalnızca SHA-256 özeti.</summary>
internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.HasOne<RefreshTokenFamily>()
               .WithMany()
               .HasForeignKey(t => t.FamilyId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.Property(t => t.TokenHash).IsRequired();

        // Her yenileme özetten bulur. Unique: iki token aynı özeti taşıyamaz (32 rastgele baytta çakışma pratikte
        // olmaz; olursa sessizce yanlış aileyi bulmak yerine kayıt hata verir).
        builder.HasIndex(t => t.TokenHash)
               .IsUnique()
               .HasDatabaseName("IX_RefreshTokens_TokenHash");

        builder.Ignore(t => t.IsConsumed);
    }
}

/// <summary>Bildirim isteyen telefon: anahtarı oturumun Id'si, oturum silinince o da gider.</summary>
internal sealed class PhoneDeviceConfiguration : IEntityTypeConfiguration<PhoneDevice>
{
    public void Configure(EntityTypeBuilder<PhoneDevice> builder)
    {
        builder.ToTable("PhoneDevices");
        builder.HasKey(d => d.FamilyId);
        builder.Property(d => d.FamilyId).ValueGeneratedNever();
        builder.HasOne<RefreshTokenFamily>().WithOne().HasForeignKey<PhoneDevice>(d => d.FamilyId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(d => d.Address).HasMaxLength(Halisaha.Application.Commands.Phones.PhoneLimits.MaxAddressLength);

        // Bir telefon tek kişiye çalar.
        builder.HasIndex(d => d.Address).IsUnique();
        builder.HasIndex(d => d.KeyHash).IsUnique();
    }
}
