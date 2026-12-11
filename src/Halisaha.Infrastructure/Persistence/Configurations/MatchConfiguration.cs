using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Halisaha.Infrastructure.Persistence.Configurations;

public class MatchConfiguration : IEntityTypeConfiguration<Match>
{
    private const int MaxFormationLength = 8;

    private static readonly ValueConverter<Formation?, string?> FormationText = new(
        formation => formation == null ? null : formation.ToString(),
        text => Parse(text));

    private static Formation? Parse(string? text) =>
        text == null ? null : Formation.TryParse(text, out var formation) ? formation : throw new InvalidOperationException($"Stored formation '{text}' is not valid.");

    public void Configure(EntityTypeBuilder<Match> builder)
    {
        builder.ToTable("Matches");

        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.HasOne(m => m.Venue)
               .WithMany()
               .HasForeignKey(m => m.VenueId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<PlayerProfile>()
               .WithMany()
               .HasForeignKey(m => m.OrganizerUserId)
               .OnDelete(DeleteBehavior.Restrict);

        // Organizatörün dizilişi (Dilim 16) "3-2-1" metni olarak; boş = kural seçer. Bozuk metin okunamaz: yalnızca domain yazar.
        builder.Property(m => m.FormationA).HasConversion(FormationText).HasMaxLength(MaxFormationLength);
        builder.Property(m => m.FormationB).HasConversion(FormationText).HasMaxLength(MaxFormationLength);

        // Dilim 22: oynanan kadronun dizilişleri, aynı biçimde. Kaynak sayı olarak; boş = fotoğraf yok (eski maç).
        builder.Property(m => m.PlayedFormationA).HasConversion(FormationText).HasMaxLength(MaxFormationLength);
        builder.Property(m => m.PlayedFormationB).HasConversion(FormationText).HasMaxLength(MaxFormationLength);
        builder.Ignore(m => m.HasPlayedLineup);

        builder.HasMany(m => m.Participations)
               .WithOne()
               .HasForeignKey(p => p.MatchId)
               .OnDelete(DeleteBehavior.Cascade);

        // Dilim 17: +1'ler satır satır; sayıları (ExternalPlayerCount) hesaplanır, kolon değil.
        builder.HasMany(m => m.Guests)
               .WithOne()
               .HasForeignKey(g => g.MatchId)
               .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(m => m.Guests).HasField("_guests");
        builder.Ignore(m => m.ExternalPlayerCount);
    }
}