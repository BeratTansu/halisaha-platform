using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 21: maçın doğurduğu bildirimler aynı SaveChanges'ta satır olur; transaction geri alınırsa onlar da gider; hesap
/// silinince alıcının satırları silinir, aktörü olduğu satırlar kalır. Her şey ayrı bir context'ten okunur.
/// </summary>
[Collection(PostgresCollection.Name)]
public class NotificationPersistenceTests(PostgresFixture fixture)
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly ListLogger<UnitOfWork> _logger = new();

    private async Task<(Guid Ahmet, Guid Mert, Guid MatchId)> OpenMatchAsync()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        return (ahmet, mert, await _graph.CreateOpenMatchAsync(ahmet, venueId));
    }

    private async Task<List<Notification>> NotificationsOfMatchAsync(Guid matchId)
    {
        await using var context = fixture.CreateContext();
        return await context.Notifications.Where(n => n.MatchId == matchId).OrderBy(n => n.CreatedAt).ToListAsync();
    }

    private async Task<Guid> MertAppliesAsync(Guid matchId, Guid mert, DateTimeOffset at)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        var application = RequestPolicy.Apply(match, mert, [], at);
        context.MatchRequests.Add(application);
        await new UnitOfWork(context, _logger).ExecuteInTransactionAsync(_ => Task.CompletedTask, CancellationToken.None);
        return application.Id;
    }

    [Fact]
    public async Task ApplyThenAccept_WritesOneRowPerEvent_ToTheRightPeople()
    {
        var (ahmet, mert, matchId) = await OpenMatchAsync();
        var requestId = await MertAppliesAsync(matchId, mert, TestClock.Now);

        await using (var context = fixture.CreateContext())
        {
            await new UnitOfWork(context, _logger).ExecuteInTransactionAsync(async ct =>
            {
                var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
                var request = await context.MatchRequests.SingleAsync(r => r.Id == requestId, ct);
                RequestPolicy.Accept(match, request, ahmet, TestClock.Now.AddMinutes(1));
            }, CancellationToken.None);
        }

        var rows = await NotificationsOfMatchAsync(matchId);
        Assert.Equal(
            [(NotificationType.ApplicationReceived, ahmet, mert), (NotificationType.ApplicationAccepted, mert, ahmet)],
            rows.Select(n => (n.Type, n.RecipientUserId, n.ActorUserId)));
        Assert.All(rows, n => Assert.Null(n.ReadAt));
        Assert.Equal(TestClock.Now.AddMinutes(1), rows[1].CreatedAt);
    }

    [Fact]
    public async Task WhenTheTransactionRollsBack_TheNotificationGoesWithTheEvent()
    {
        var (_, mert, matchId) = await OpenMatchAsync();

        await using (var context = fixture.CreateContext())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new UnitOfWork(context, _logger).ExecuteInTransactionAsync(async ct =>
                {
                    var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
                    context.MatchRequests.Add(RequestPolicy.Apply(match, mert, [], TestClock.Now));
                    await context.SaveChangesAsync(ct); // satırlar gerçekten veritabanına gitti...
                    throw new InvalidOperationException("sonraki adım patladı"); // ...ve geri alınıyor
                }, CancellationToken.None));
        }

        Assert.Empty(await NotificationsOfMatchAsync(matchId));
        await using var check = fixture.CreateContext();
        Assert.False(await check.MatchRequests.AnyAsync(r => r.MatchId == matchId));
    }

    [Fact]
    public async Task ASecondSaveChanges_DoesNotWriteTheSameNotificationAgain()
    {
        var (_, mert, matchId) = await OpenMatchAsync();

        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            context.MatchRequests.Add(RequestPolicy.Apply(match, mert, [], TestClock.Now));
            await context.SaveChangesAsync();
            await context.SaveChangesAsync();
        }

        Assert.Single(await NotificationsOfMatchAsync(matchId));
    }

    [Fact]
    public async Task Anonymizing_DeletesTheRecipientsRows_AndKeepsTheOnesHeCaused()
    {
        var (ahmet, mert, matchId) = await OpenMatchAsync();
        var requestId = await MertAppliesAsync(matchId, mert, TestClock.Now); // Ahmet'e "Mert başvurdu" (aktör Mert)
        await using (var context = fixture.CreateContext())
        {
            await new UnitOfWork(context, _logger).ExecuteInTransactionAsync(async ct =>
            {
                var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
                var request = await context.MatchRequests.SingleAsync(r => r.Id == requestId, ct);
                RequestPolicy.Reject(match, request, ahmet, TestClock.Now); // Mert'e "Ahmet reddetti"
            }, CancellationToken.None);
        }

        await using (var context = fixture.CreateContext())
        {
            Assert.True(await new AccountStore(context).AnonymizeAsync(mert, CancellationToken.None));
        }

        var left = Assert.Single(await NotificationsOfMatchAsync(matchId));
        Assert.Equal((NotificationType.ApplicationReceived, ahmet, mert), (left.Type, left.RecipientUserId, left.ActorUserId));
    }
}
