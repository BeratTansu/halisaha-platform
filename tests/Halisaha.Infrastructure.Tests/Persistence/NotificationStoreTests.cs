using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 21, NotificationStore gerçek PostgreSQL'de: liste ve sayı yalnızca alıcının ve pencere içindekiler; okundu yalnızca
/// alıcının, sınıra kadar olanları ve okunmuşun zamanını ezmeden; temizlik yalnızca eskileri siler.
/// Her test kendi maçını ve oyuncularını kurar; bildirimler gerçek domain kurallarıyla doğar (başvuru = organizatöre bildirim).
/// </summary>
[Collection(PostgresCollection.Name)]
public class NotificationStoreTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);

    /// <summary>Ahmet'in maçına <paramref name="applicants"/> oyuncu sırayla (dakika arayla) başvurur: Ahmet'e o kadar bildirim.</summary>
    private async Task<(Guid Ahmet, Guid MatchId, List<Guid> Players)> AhmetsMatchWithApplicationsAsync(int applicants)
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var matchId = await _graph.CreateOpenMatchAsync(ahmet, venueId);
        var players = new List<Guid>();
        for (var i = 0; i < applicants; i++)
        {
            var player = await _graph.CreatePlayerAsync(districtId);
            players.Add(player);
            await using var context = fixture.CreateContext();
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            context.MatchRequests.Add(RequestPolicy.Apply(match, player, [], T0.AddMinutes(i)));
            await context.SaveChangesAsync();
        }

        return (ahmet, matchId, players);
    }

    private NotificationStore Store(HalisahaDbContext context) => new(context);

    [Fact]
    public async Task List_IsTheRecipientsOwn_NewestFirst_WithActorShortNameAndVenue()
    {
        var (ahmet, matchId, players) = await AhmetsMatchWithApplicationsAsync(2);

        await using var context = fixture.CreateContext();
        var list = await Store(context).ListAsync(ahmet, T0.AddDays(-30), 50, CancellationToken.None);

        Assert.Equal([T0.AddMinutes(1), T0], list.Select(n => n.CreatedAt));
        Assert.All(list, n => Assert.Equal((NotificationType.ApplicationReceived, matchId, "Test O.", false), (n.Type, n.MatchId, n.ActorName, n.IsRead)));
        Assert.Equal(TestClock.StartsAt, list[0].MatchStartsAt);
        Assert.False(string.IsNullOrEmpty(list[0].VenueName));
        Assert.Empty(await Store(context).ListAsync(players[0], T0.AddDays(-30), 50, CancellationToken.None));
    }

    [Fact]
    public async Task List_RespectsTheWindowAndTheLimit()
    {
        var (ahmet, _, _) = await AhmetsMatchWithApplicationsAsync(3); // T0, T0+1dk, T0+2dk

        await using var context = fixture.CreateContext();
        var sinceSecond = await Store(context).ListAsync(ahmet, T0.AddMinutes(1), 50, CancellationToken.None);
        var limited = await Store(context).ListAsync(ahmet, T0.AddDays(-30), 2, CancellationToken.None);

        Assert.Equal([T0.AddMinutes(2), T0.AddMinutes(1)], sinceSecond.Select(n => n.CreatedAt)); // sınır dahil
        Assert.Equal([T0.AddMinutes(2), T0.AddMinutes(1)], limited.Select(n => n.CreatedAt)); // en yeniler kalır
    }

    [Fact]
    public async Task MarkRead_OnlyTheRecipients_UpToTheBoundary_AndKeepsTheFirstReadTime()
    {
        var (ahmet, _, players) = await AhmetsMatchWithApplicationsAsync(3);
        var firstRead = T0.AddHours(1);

        await using (var context = fixture.CreateContext())
        {
            Assert.Equal(0, await Store(context).MarkReadAsync(players[0], T0.AddDays(1), firstRead, CancellationToken.None)); // başkası
            Assert.Equal(2, await Store(context).MarkReadAsync(ahmet, T0.AddMinutes(1), firstRead, CancellationToken.None)); // sınır dahil
            Assert.Equal(1, await Store(context).MarkReadAsync(ahmet, T0.AddDays(1), firstRead.AddHours(1), CancellationToken.None));
            Assert.Equal(0, await Store(context).CountUnreadAsync(ahmet, T0.AddDays(-30), CancellationToken.None));
        }

        await using var check = fixture.CreateContext();
        var readAts = await check.Notifications.Where(n => n.RecipientUserId == ahmet).OrderBy(n => n.CreatedAt).Select(n => n.ReadAt).ToListAsync();
        Assert.Equal([firstRead, firstRead, firstRead.AddHours(1)], readAts);
    }

    [Fact]
    public async Task CountUnread_CountsOnlyUnreadInsideTheWindow()
    {
        var (ahmet, _, _) = await AhmetsMatchWithApplicationsAsync(3);

        await using var context = fixture.CreateContext();
        await Store(context).MarkReadAsync(ahmet, T0, T0.AddHours(1), CancellationToken.None);

        Assert.Equal(2, await Store(context).CountUnreadAsync(ahmet, T0.AddDays(-30), CancellationToken.None));
        Assert.Equal(1, await Store(context).CountUnreadAsync(ahmet, T0.AddMinutes(2), CancellationToken.None));
    }

    [Fact]
    public async Task DeleteOlderThan_RemovesOnlyRowsBeforeTheCutoff()
    {
        var (ahmet, _, _) = await AhmetsMatchWithApplicationsAsync(3);

        await using (var context = fixture.CreateContext())
        {
            // Paylaşılan veritabanında başka testlerin satırları da T0 civarında: sayıyı değil bu alıcının kalanını ölç.
            await Store(context).DeleteOlderThanAsync(T0.AddMinutes(1), CancellationToken.None);
        }

        await using var check = fixture.CreateContext();
        var left = await check.Notifications.Where(n => n.RecipientUserId == ahmet).OrderBy(n => n.CreatedAt).Select(n => n.CreatedAt).ToListAsync();
        Assert.Equal([T0.AddMinutes(1), T0.AddMinutes(2)], left); // sınırdaki kalır
    }
}
