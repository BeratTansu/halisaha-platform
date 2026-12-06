using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// AddMatchGuests (Dilim 17, G1): eski sayı kadar adsız +1 satırı kurulur, sayı kolonu gider; geri alınca sayı satırlardan
/// yeniden hesaplanır. Kendi boş veritabanıyla çalışır.
/// </summary>
[Collection(LocationSeedCollection.Name)]
public sealed class GuestMigrationTests(LocationSeedFixture fixture)
{
    private const string BeforeGuests = "20261205211306_AddAccountDeletion";
    private const string Guests = "20261206080412_AddMatchGuests";

    [Fact]
    public async Task OldCounts_BecomeNamelessGuestRows_AndComeBackOnDown()
    {
        var options = await fixture.CreateEmptyDatabaseAsync();
        await using var context = new HalisahaDbContext(options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeGuests);
        var (three, none) = (Guid.NewGuid(), Guid.NewGuid());
        await InsertLegacyMatchesAsync(context, (three, 3), (none, 0));

        await migrator.MigrateAsync(Guests);

        var rows = await context.Database
            .SqlQuery<GuestRow>($"SELECT \"MatchId\", \"Ordinal\", \"DisplayName\" FROM \"MatchGuests\" ORDER BY \"Ordinal\"")
            .ToListAsync();
        Assert.Equal([(three, 1), (three, 2), (three, 3)], rows.Select(r => (r.MatchId, r.Ordinal)));
        Assert.All(rows, r => Assert.Null(r.DisplayName));

        await migrator.MigrateAsync(BeforeGuests);

        var counts = await context.Database
            .SqlQuery<CountRow>($"SELECT \"Id\", \"ExternalPlayerCount\" AS \"Count\" FROM \"Matches\" ORDER BY \"ExternalPlayerCount\"")
            .ToListAsync();
        Assert.Equal([(none, 0), (three, 3)], counts.Select(c => (c.Id, c.Count)));
    }

    private sealed record GuestRow(Guid MatchId, int Ordinal, string? DisplayName);

    private sealed record CountRow(Guid Id, int Count);

    private static async Task InsertLegacyMatchesAsync(HalisahaDbContext context, params (Guid Id, int External)[] matches)
    {
        var organizerId = Guid.NewGuid();
        var email = $"{organizerId:N}@test.local";
        var districtId = await context.Districts.OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail", "FirstName", "LastName", "CreatedAt",
                "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount", "ShowPhoneOnRoster")
            VALUES ({organizerId}, {organizerId.ToString()}, {organizerId.ToString().ToUpperInvariant()}, {email}, {email.ToUpperInvariant()},
                'Eski', 'Oyuncu', now(), false, false, false, true, 0, false)
            """);
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO "PlayerProfiles" ("UserId", "PreferredPosition", "SkillLevel", "PreferredDistrictId", "Code")
            VALUES ({organizerId}, 4, 3, {districtId}, 'ABCD2345')
            """);
        var venueId = await context.Database
            .SqlQuery<int>($"INSERT INTO \"Venues\" (\"Name\", \"Address\", \"Latitude\", \"Longitude\", \"DistrictId\", \"IsActive\") VALUES ('Saha', 'Adres', 40.9, 29.1, {districtId}, true) RETURNING \"Id\" AS \"Value\"")
            .ToListAsync();
        foreach (var (id, external) in matches)
        {
            await context.Database.ExecuteSqlAsync($"""
                INSERT INTO "Matches" ("Id", "VenueId", "OrganizerUserId", "Type", "StartsAt", "Capacity", "ExternalPlayerCount", "Status", "CreatedAt")
                VALUES ({id}, {venueId[0]}, {organizerId}, 0, now() + interval '1 day', 14, {external}, 0, now())
                """);
        }
    }
}
