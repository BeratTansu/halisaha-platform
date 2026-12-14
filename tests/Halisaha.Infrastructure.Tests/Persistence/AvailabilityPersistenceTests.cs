using Halisaha.Application.Commands.Availability;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>Dilim 27 gerçek PostgreSQL'de: müsaitlik satırı, yerine yazma, süresi dolanların temizliği, hesap silme.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AvailabilityPersistenceTests(PostgresFixture fixture)
{
    private static readonly TimeZoneInfo Turkey = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly DateTimeOffset T0 = TestClock.Now; // 1 Kasım 2026 pazar 15:00 Türkiye
    private static readonly DateOnly Today = new(2026, 11, 1);
    private readonly GraphBuilder _graph = new(fixture);

    private static AvailabilityChoice Choice(int[] districts, bool repeats = false) => new(
        [Today.AddDays(4)], AvailabilitySlots.Evening | AvailabilitySlots.Night, PositionSet.Goalkeeper | PositionSet.Defender,
        districts, AvailabilityVisibility.KnownOnly, repeats);

    private async Task<Guid> SaveAsync(int districtId, DateTimeOffset now, bool repeats = false)
    {
        var player = await _graph.CreatePlayerAsync(districtId);
        await using var context = fixture.CreateContext();
        new AvailabilityRepository(context).Add(new PlayerAvailability(player, Choice([districtId], repeats), DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Turkey).DateTime), Turkey, now));
        await context.SaveChangesAsync();
        return player;
    }

    [Fact]
    public async Task Availability_RoundTrips_WithFlagsAndDistricts()
    {
        var (kadikoy, uskudar) = (await _graph.CreateDistrictAsync(), await _graph.CreateDistrictAsync());
        var ahmet = await _graph.CreatePlayerAsync(kadikoy);
        await using (var context = fixture.CreateContext())
        {
            context.PlayerAvailabilities.Add(new PlayerAvailability(ahmet, Choice([kadikoy, uskudar], repeats: true), Today, Turkey, T0));
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var stored = await new AvailabilityRepository(reader).GetAsync(ahmet, CancellationToken.None);

        Assert.NotNull(stored);
        Assert.Equal(Weekdays.Thursday, stored.Days);
        Assert.Equal(AvailabilitySlots.Evening | AvailabilitySlots.Night, stored.Slots);
        Assert.Equal(PositionSet.Goalkeeper | PositionSet.Defender, stored.Positions);
        Assert.Equal([kadikoy, uskudar], stored.DistrictIds);
        Assert.Equal(AvailabilityVisibility.KnownOnly, stored.Visibility);
        Assert.True(stored.Repeats);
        Assert.Equal(T0.AddDays(28), stored.ExpiresAt);
        Assert.Equal(T0, stored.CreatedAt);
    }

    [Fact]
    public async Task Replace_UpdatesTheSameRow()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await SaveAsync(districtId, T0);

        await using (var context = fixture.CreateContext())
        {
            var row = await new AvailabilityRepository(context).GetAsync(ahmet, CancellationToken.None);
            row!.Replace(Choice([districtId]) with { Days = [Today], Slots = AvailabilitySlots.Day }, Today, Turkey, T0.AddMinutes(5));
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var stored = await reader.PlayerAvailabilities.SingleAsync(a => a.UserId == ahmet);
        Assert.Equal((Weekdays.Sunday, AvailabilitySlots.Day, T0.AddMinutes(5)), (stored.Days, stored.Slots, stored.UpdatedAt));
    }

    [Fact]
    public async Task SecondFirstWrite_IsAConcurrencyConflict()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await SaveAsync(districtId, T0);

        await using var context = fixture.CreateContext();
        context.PlayerAvailabilities.Add(new PlayerAvailability(ahmet, Choice([districtId]), Today, Turkey, T0));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.True(PostgresErrorTranslator.TryTranslate(error, out var translated));
        Assert.Equal("system.concurrency_conflict", translated.Code);
    }

    [Fact]
    public async Task Delete_RemovesOnlyHisRow()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (ahmet, mert) = (await SaveAsync(districtId, T0), await SaveAsync(districtId, T0));

        await using var context = fixture.CreateContext();
        var repository = new AvailabilityRepository(context);
        Assert.Equal(1, await repository.DeleteAsync(ahmet, CancellationToken.None));
        Assert.Equal(0, await repository.DeleteAsync(ahmet, CancellationToken.None));

        Assert.False(await context.PlayerAvailabilities.AnyAsync(a => a.UserId == ahmet));
        Assert.True(await context.PlayerAvailabilities.AnyAsync(a => a.UserId == mert));
    }

    [Fact]
    public async Task Cleanup_DeletesTheExpiredOnes_AtTheirEnd()
    {
        var districtId = await _graph.CreateDistrictAsync();
        // Tek seferlik: perşembe gecesi seçili → cuma 06:00 Türkiye (03:00 UTC) biter.
        var oneOff = await SaveAsync(districtId, T0);
        var weekly = await SaveAsync(districtId, T0, repeats: true);
        var end = new DateTimeOffset(2026, 11, 6, 3, 0, 0, TimeSpan.Zero);

        await using var context = fixture.CreateContext();
        var handler = new CleanUpAvailabilityHandler(new AvailabilityRepository(context), new FixedTimeProvider(end.AddTicks(-1)));
        await handler.HandleAsync(CancellationToken.None);
        Assert.True(await context.PlayerAvailabilities.AnyAsync(a => a.UserId == oneOff));

        await new CleanUpAvailabilityHandler(new AvailabilityRepository(context), new FixedTimeProvider(end)).HandleAsync(CancellationToken.None);

        Assert.False(await context.PlayerAvailabilities.AnyAsync(a => a.UserId == oneOff));
        Assert.True(await context.PlayerAvailabilities.AnyAsync(a => a.UserId == weekly));
    }

    [Fact]
    public async Task AccountDeletion_DeletesTheAvailability()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (ahmet, mert) = (await SaveAsync(districtId, T0), await SaveAsync(districtId, T0));

        await using (var context = fixture.CreateContext())
        {
            Assert.True(await new AccountStore(context).AnonymizeAsync(ahmet, CancellationToken.None));
        }

        await using var reader = fixture.CreateContext();
        Assert.False(await reader.PlayerAvailabilities.AnyAsync(a => a.UserId == ahmet));
        Assert.True(await reader.PlayerAvailabilities.AnyAsync(a => a.UserId == mert));
    }
}
