using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

public class VenueConfiguration : IEntityTypeConfiguration<Venue>
{
    public void Configure(EntityTypeBuilder<Venue> builder)
    {
        builder.ToTable("Venues");

        // Id'yi veritabanı üretir (sahaları Admin ekler); convention'ın identity kolonu bilinçli olarak korunur.

        // Dilim 36: bilinmeyen boş kalır. Dizinin veritabanı varsayılanı şart: şema güncellenirken eski sürüm bu kolonu bilmeden saha ekler.
        builder.Property(v => v.Phone).HasMaxLength(11);
        builder.Property(v => v.TeamSizes).IsRequired().HasDefaultValueSql("'{}'::integer[]");

        builder.HasOne(v => v.District)
               .WithMany()
               .HasForeignKey(v => v.DistrictId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
