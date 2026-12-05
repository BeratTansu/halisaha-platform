using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// AddPlayerCode migration'ı, kod alanı yokken kaydolmuş oyuncuların olduğu bir veritabanında (Dilim 10): her profile
/// geçerli ve farklı bir kod verir, sonra kolonu zorunlu yapar ve benzersizliği kurar. Kendi boş veritabanıyla çalışır.
/// </summary>
[Collection(LocationSeedCollection.Name)]
public sealed class PlayerCodeMigrationTests(LocationSeedFixture fixture)
{
    private const string BeforePlayerCode = "20261105090302_InitialCreate";

    // Dilim 17'den önceki son migration: kod o zamana kadar zorunluydu; AddAccountDeletion silinmiş hesapta NULL'a izin verir.
    private const string BeforeAccountDeletion = "20261205184137_AddLineupLayout";

    [Fact]
    public async Task ExistingProfiles_EachGetAValidDistinctCode_AndTheColumnBecomesRequiredAndUnique()
    {
        var options = await fixture.CreateEmptyDatabaseAsync();
        await using var context = new HalisahaDbContext(options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforePlayerCode);
        var userIds = Enumerable.Range(0, 25).Select(_ => Guid.NewGuid()).ToList();
        var districtId = await context.Districts.OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
        foreach (var userId in userIds)
        {
            await InsertLegacyPlayerAsync(context, userId, districtId);
        }

        await migrator.MigrateAsync(BeforeAccountDeletion);

        var codes = await context.PlayerProfiles.Select(p => p.Code!).ToListAsync();
        Assert.Equal(userIds.Count, codes.Count);
        Assert.All(codes, code => Assert.True(PlayerCodes.IsValid(code), code));
        Assert.Equal(codes.Count, codes.Distinct().Count());

        var duplicate = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlAsync($"UPDATE \"PlayerProfiles\" SET \"Code\" = {codes[0]} WHERE \"UserId\" = {userIds[1]}"));
        Assert.Equal(("23505", "IX_PlayerProfiles_Code"), (duplicate.SqlState, duplicate.ConstraintName));
        var missing = await Assert.ThrowsAsync<PostgresException>(() =>
            context.Database.ExecuteSqlAsync($"UPDATE \"PlayerProfiles\" SET \"Code\" = NULL WHERE \"UserId\" = {userIds[2]}"));
        Assert.Equal("23502", missing.SqlState); // NOT NULL
    }

    [Fact]
    public async Task AfterAccountDeletion_DeletedProfilesHaveNoCode_TheOthersStayUnique()
    {
        var options = await fixture.CreateEmptyDatabaseAsync();
        await using var context = new HalisahaDbContext(options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforePlayerCode);
        var userIds = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
        var districtId = await context.Districts.OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
        foreach (var userId in userIds)
        {
            await InsertLegacyPlayerAsync(context, userId, districtId);
        }

        await migrator.MigrateAsync("20261205211306_AddAccountDeletion");

        // İki silinmiş hesap: ikisinin de kodu NULL (benzersiz index NULL'ları birbirine eşit saymaz).
        foreach (var userId in userIds.Take(2))
        {
            Assert.Equal(1, await context.Database.ExecuteSqlAsync($"UPDATE \"PlayerProfiles\" SET \"Code\" = NULL WHERE \"UserId\" = {userId}"));
        }

        var code = await context.PlayerProfiles.Where(p => p.UserId == userIds[2]).Select(p => p.Code).SingleAsync();
        Assert.True(PlayerCodes.IsValid(code!));
    }

    [Fact]
    public async Task OnAnEmptyTable_TheMigrationRunsAndCanBeRolledBack()
    {
        var options = await fixture.CreateEmptyDatabaseAsync();
        await using var context = new HalisahaDbContext(options);
        var migrator = context.GetService<IMigrator>();

        await migrator.MigrateAsync();
        await migrator.MigrateAsync(BeforePlayerCode); // Down: index ve kolon gider

        var hasColumn = await context.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_name = 'PlayerProfiles' AND column_name = 'Code') AS \"Value\"")
            .SingleAsync();
        Assert.False(hasColumn);
    }

    /// <summary>Kod kolonu yokken kaydolmuş oyuncu: EF modeli artık Code bildiği için ham SQL ile.</summary>
    private static async Task InsertLegacyPlayerAsync(HalisahaDbContext context, Guid userId, int districtId)
    {
        var email = $"{userId:N}@test.local";
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "FirstName", "LastName", "CreatedAt",
                "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
            VALUES ({userId}, {userId.ToString()}, {userId.ToString().ToUpperInvariant()}, {email}, {email.ToUpperInvariant()}, 'Eski', 'Oyuncu', now(),
                false, false, false, true, 0)
            """);
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO "PlayerProfiles" ("UserId", "PreferredPosition", "SkillLevel", "PreferredDistrictId")
            VALUES ({userId}, 4, 3, {districtId})
            """);
    }
}
