using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>
/// MVP oyları (Dilim 22). Kimseye gösterilmez; yalnızca sonuç hesaplanır. Oy verenin hesabı silinince satırları silinir
/// (AccountStore): veri envanteri \"oy veren silinince oy silinir\".
/// </summary>
public class MvpVoteConfiguration : IEntityTypeConfiguration<MvpVote>
{
    public void Configure(EntityTypeBuilder<MvpVote> builder)
    {
        builder.ToTable("MvpVotes", table => table.HasCheckConstraint(
            "CK_MvpVotes_OneCandidate", "(\"CandidatePlayerId\" IS NULL) <> (\"CandidateGuestId\" IS NULL)"));

        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Ignore(v => v.Candidate);

        builder.HasOne<Match>().WithMany().HasForeignKey(v => v.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(v => v.VoterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PlayerProfile>().WithMany().HasForeignKey(v => v.CandidatePlayerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MatchGuest>().WithMany().HasForeignKey(v => v.CandidateGuestId).OnDelete(DeleteBehavior.Restrict);

        // Bir maçta bir oy. Eşzamanlı iki istekte ikinci insert 23505 alır; PostgresErrorTranslator mvp.already_voted'a (409) çevirir.
        builder.HasIndex(v => new { v.MatchId, v.VoterId }).IsUnique().HasDatabaseName("IX_MvpVotes_MatchId_VoterId");
    }
}
