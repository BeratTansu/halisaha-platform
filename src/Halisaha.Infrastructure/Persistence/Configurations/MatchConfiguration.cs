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
        builder.ToTable("Matches", table =>
        {
            table.HasCheckConstraint("CK_Matches_Score", "(\"ScoreA\" IS NULL) = (\"ScoreB\" IS NULL)");
            table.HasCheckConstraint("CK_Matches_PricePerPlayer", "\"PricePerPlayer\" > 0");
        });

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
        builder.Ignore(m => m.Score);

        // Dilim 22 (N22-8): açıklanmış MVP'ler maçın satırları (beraberlikte birden çok). Bir kez yazılır; üye ya da +1, tam biri.
        builder.OwnsMany(m => m.Mvps, mvps =>
        {
            mvps.ToTable("MatchMvps", table => table.HasCheckConstraint(
                "CK_MatchMvps_OneWinner", "(\"PlayerId\" IS NULL) <> (\"GuestId\" IS NULL)"));
            mvps.WithOwner().HasForeignKey("MatchId");
            mvps.HasKey(x => x.Id);
            mvps.Property(x => x.Id).ValueGeneratedNever();
            mvps.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.PlayerId).OnDelete(DeleteBehavior.Restrict);
            mvps.HasOne<MatchGuest>().WithMany().HasForeignKey(x => x.GuestId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(m => m.Mvps).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Dilim 35: haftalık zincir. Bir maçın en çok bir "haftaya"sı olur; iş iki kopyada birden çalışırsa ikincisi burada da durur.
        builder.HasOne<Match>()
               .WithMany()
               .HasForeignKey(m => m.PreviousMatchId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => m.PreviousMatchId, "IX_Matches_PreviousMatchId").IsUnique();

        // Arka plan işi 10 dakikada bir sorar; tekrar eden maç az, index yalnızca onları tutar.
        builder.HasIndex(m => m.StartsAt, "IX_Matches_StartsAt_RepeatsWeekly").HasFilter("\"RepeatsWeekly\"");

        // Karar 42: takım maçı. Takım satırı silinmez (kapanır). IsListed'in varsayılanı doğru: şemayı günceller güncellemez çalışan eski
        // sürüm kolonu bilmeden maç açar. Sentinel de doğru: EF "yanlış"ı varsayılan sanıp yazmadan geçmesin.
        builder.HasOne<Squad>()
               .WithMany()
               .HasForeignKey(m => m.SquadId)
               .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.SquadId, m.StartsAt }, "IX_Matches_SquadId_StartsAt").HasFilter("\"SquadId\" IS NOT NULL");

        // Karar 42, Paket 2: bağın iki ucu farklı yarıda; aynı bağa üçüncü maç giremez. "Rakip bul" yalnızca arayanları okur.
        builder.Ignore(m => m.Opponent);
        builder.HasIndex(m => new { m.PairingId, m.PairingSide }, "IX_Matches_PairingId_PairingSide").IsUnique();
        builder.HasIndex(m => m.StartsAt, "IX_Matches_StartsAt_SeeksOpponent").HasFilter("\"SeeksOpponentSince\" IS NOT NULL");
        builder.Property(m => m.IsListed).HasDefaultValue(true).HasSentinel(true);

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