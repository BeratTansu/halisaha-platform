using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Halisaha.Infrastructure.Persistence.Configurations;

// Dilim 26: arkadaşlık tabloları. Hepsi kullanıcıya bağlı ve kullanıcıyla gider (Cascade); kullanıcı satırı hiç silinmediği için
// (hesap silme anonimleştirir) asıl temizlik AccountStore'da. Cascade yalnızca ileride gerçek silme olursa diye.

/// <summary>Arkadaşlık: yönsüz tek satır, küçük Id önce (CHECK). Birincil anahtar çifti tekil kılar.</summary>
public class FriendshipConfiguration : IEntityTypeConfiguration<Friendship>
{
    public void Configure(EntityTypeBuilder<Friendship> builder)
    {
        builder.ToTable("Friendships", table =>
            table.HasCheckConstraint("CK_Friendships_Ordered", "\"UserAId\" < \"UserBId\""));
        builder.HasKey(f => new { f.UserAId, f.UserBId }).HasName("PK_Friendships");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(f => f.UserAId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(f => f.UserBId).OnDelete(DeleteBehavior.Cascade);
        // "Mert'in arkadaşları" iki kolondan sorulur: UserAId birincil anahtarın başı, UserBId'nin kendi index'i.
        builder.HasIndex(f => f.UserBId, "IX_Friendships_UserBId");
    }
}

/// <summary>Arkadaşlık isteği. Bir yönde en fazla bir açık (Pending) satır: eşzamanlı ikinci istek 23505 → friend.request_pending.</summary>
public class FriendRequestConfiguration : IEntityTypeConfiguration<FriendRequest>
{
    public void Configure(EntityTypeBuilder<FriendRequest> builder)
    {
        builder.ToTable("FriendRequests");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.SenderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.RecipientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => new { r.SenderId, r.RecipientId }, "IX_FriendRequests_SenderId_RecipientId_Pending")
               .IsUnique()
               .HasFilter($"\"Status\" = {(int)FriendRequestStatus.Pending}");
        // "Gelen istekler" ve saatlik sayım (gönderenin son bir saati).
        builder.HasIndex(r => r.RecipientId, "IX_FriendRequests_RecipientId");
        builder.HasIndex(r => new { r.SenderId, r.CreatedAt }, "IX_FriendRequests_SenderId_CreatedAt");
    }
}

/// <summary>Davet bağlantısı. Kişi başına en fazla bir iptal edilmemiş satır (yenisi eskisini iptal eder).</summary>
public class FriendLinkConfiguration : IEntityTypeConfiguration<FriendLink>
{
    public void Configure(EntityTypeBuilder<FriendLink> builder)
    {
        builder.ToTable("FriendLinks");
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(l => l.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => l.OwnerId, "IX_FriendLinks_OwnerId_Active")
               .IsUnique()
               .HasFilter("\"RevokedAt\" IS NULL");
    }
}

/// <summary>Engel. Birincil anahtar çift; "beni kim engelledi" sorusu için BlockedId index'i.</summary>
public class UserBlockConfiguration : IEntityTypeConfiguration<UserBlock>
{
    public void Configure(EntityTypeBuilder<UserBlock> builder)
    {
        builder.ToTable("UserBlocks", table =>
            table.HasCheckConstraint("CK_UserBlocks_NotSelf", "\"BlockerId\" <> \"BlockedId\""));
        builder.HasKey(b => new { b.BlockerId, b.BlockedId }).HasName("PK_UserBlocks");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.BlockerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(b => b.BlockedId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(b => b.BlockedId, "IX_UserBlocks_BlockedId");
    }
}
