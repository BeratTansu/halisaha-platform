using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>
/// Dışarıdan gelenler (Dilim 17). Maçla ilişkisi <see cref="MatchConfiguration"/>'da (ilişki sahipliği kuralı). Ad yalnızca
/// kısa hâliyle ("Eren E."; en fazla 30 + 3 karakter). Maçtaki sırası tekil: aynı numara iki kez verilmez.
/// </summary>
public class MatchGuestConfiguration : IEntityTypeConfiguration<MatchGuest>
{
    public const int MaxDisplayNameLength = 40;

    public void Configure(EntityTypeBuilder<MatchGuest> builder)
    {
        builder.ToTable("MatchGuests", table => table.HasCheckConstraint(
            "CK_MatchGuests_Stats", "(\"Goals\" IS NULL) = (\"Assists\" IS NULL)"));
        builder.Ignore(g => g.Stats);

        // Id'yi domain üretir (Karar 10: ValueGeneratedNever, yoksa yüklenmiş maça eklenen +1 UPDATE sanılır).
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.DisplayName).HasMaxLength(MaxDisplayNameLength);
        builder.HasIndex(g => new { g.MatchId, g.Ordinal }).IsUnique();
    }
}
