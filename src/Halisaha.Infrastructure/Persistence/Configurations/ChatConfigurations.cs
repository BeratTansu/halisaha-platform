using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

/// <summary>Sohbet mesajları (Dilim 32). Kullanıcı satırı silinmez, anonimleşir; mesajları AccountStore siler.</summary>
public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("ChatMessages", table =>
        {
            table.HasCheckConstraint("CK_ChatMessages_OneTarget", "(\"MatchId\" IS NULL) <> (\"RecipientId\" IS NULL)");
            // Dilim 33: "sildim" dediği metin gerçekten yok; kural değişse bile yarım silinmiş satır yazılamaz.
            table.HasCheckConstraint("CK_ChatMessages_DeletedHasNoText", "\"DeletedAt\" IS NULL OR \"Text\" = ''");
        });
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Text).HasMaxLength(ChatPolicy.MaxLength);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.SenderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(m => m.RecipientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Match>().WithMany().HasForeignKey(m => m.MatchId).OnDelete(DeleteBehavior.Cascade);

        // Maç sohbeti ve okunmamış sayısı "bu maç, şu andan sonra" diye sorar.
        builder.HasIndex(m => new { m.MatchId, m.SentAt }, "IX_ChatMessages_MatchId_SentAt");
        // Gönderenin hızı ve konuşmanın bir yönü; öbür yönü ve okunmamışı alıcıdan.
        builder.HasIndex(m => new { m.SenderId, m.SentAt }, "IX_ChatMessages_SenderId_SentAt");
        builder.HasIndex(m => new { m.RecipientId, m.SentAt }, "IX_ChatMessages_RecipientId_SentAt");
    }
}

/// <summary>Kişi başına tek satır. Yazan tek yer ChatStore (upsert).</summary>
public class ChatDeliveryConfiguration : IEntityTypeConfiguration<ChatDelivery>
{
    public void Configure(EntityTypeBuilder<ChatDelivery> builder)
    {
        builder.ToTable("ChatDeliveries");
        builder.HasKey(d => d.UserId);
        builder.HasOne<ApplicationUser>().WithOne().HasForeignKey<ChatDelivery>(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Maç sohbetinde kişi başına okunan son an. Yazan tek yer ChatStore (upsert).</summary>
public class MatchChatReadConfiguration : IEntityTypeConfiguration<MatchChatRead>
{
    public void Configure(EntityTypeBuilder<MatchChatRead> builder)
    {
        builder.ToTable("MatchChatReads");
        builder.HasKey(r => new { r.MatchId, r.UserId });
        builder.HasOne<Match>().WithMany().HasForeignKey(r => r.MatchId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
