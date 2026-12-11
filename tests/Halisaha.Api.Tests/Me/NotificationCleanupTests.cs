using Halisaha.Api.Notifications;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Rules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Dilim 21, 21-6 A: temizlik işi uygulamada kayıtlı (testlerde kapalı) ve bir turda yalnızca 30 günden eski bildirimleri siler.
/// Eski satır, domain kuralıyla 31 gün önceki bir "şimdi"de doğurulur; yenisi bugün.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class NotificationCleanupTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public void TheCleanupIsRegistered_UnlessTurnedOff()
    {
        using var enabled = fixture.CreateFactory(builder => builder.UseSetting(NotificationCleanupService.EnabledSetting, "true"));

        Assert.Contains(enabled.Services.GetServices<IHostedService>(), service => service is NotificationCleanupService);
        Assert.DoesNotContain(fixture.Factory.Services.GetServices<IHostedService>(), service => service is NotificationCleanupService);
    }

    [Fact]
    public async Task OneRun_DeletesOnlyNotificationsOlderThan30Days()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Koç");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        var now = DateTimeOffset.UtcNow;
        await ApplyAtAsync(matchId, mert.UserId, now.AddDays(-31)); // eski
        await ApplyAtAsync(matchId, emre.UserId, now.AddDays(-29)); // pencere içinde

        using var enabled = fixture.CreateFactory(builder => builder.UseSetting(NotificationCleanupService.EnabledSetting, "true"));
        var cleanup = enabled.Services.GetServices<IHostedService>().OfType<NotificationCleanupService>().Single();
        await cleanup.RunOnceAsync(CancellationToken.None);

        var left = await fixture.QueryAsync(context =>
            context.Notifications.Where(n => n.MatchId == matchId).Select(n => n.ActorUserId).ToListAsync());
        Assert.Equal([emre.UserId], left);
    }

    private Task ApplyAtAsync(Guid matchId, Guid playerId, DateTimeOffset at) =>
        fixture.QueryAsync(async context =>
        {
            var match = await context.Matches.Include(m => m.Participations).SingleAsync(m => m.Id == matchId);
            context.MatchRequests.Add(RequestPolicy.Apply(match, playerId, [], at));
            return await context.SaveChangesAsync();
        });
}
