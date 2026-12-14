using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26, bildirim ve saklama gerçek PostgreSQL'de: kimi tanıyorsun (B6), bildiren hesabını silince adı gider ama bildirim kalır,
/// saklama temizliği yalnızca süresi dolanları siler.
/// </summary>
[Collection(PostgresCollection.Name)]
public class ReportStoreTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private static readonly FriendPair Empty = new(null, false, []);
    private readonly GraphBuilder _graph = new(fixture);

    private async Task<bool> AcquaintedAsync(Guid reporter, Guid reported, DateTimeOffset since)
    {
        await using var context = fixture.CreateContext();
        return await new ReportStore(context).AreAcquaintedAsync(reporter, reported, since, CancellationToken.None);
    }

    [Fact]
    public async Task Acquainted_Friends_IncomingRequest_ButNotYourOwnRequest()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (ahmet, mert, emre, can) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId),
            await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        await using (var context = fixture.CreateContext())
        {
            context.AddRange(
                FriendshipPolicy.JoinByLink(new FriendLink(ahmet, T0), mert, Empty, 0, 0, T0)!,
                FriendshipPolicy.Send(emre, ahmet, Empty, 0, 0, 0, T0).Created!);
            await context.SaveChangesAsync();
        }

        Assert.True(await AcquaintedAsync(ahmet, mert, T0));
        Assert.True(await AcquaintedAsync(mert, ahmet, T0));
        Assert.True(await AcquaintedAsync(ahmet, emre, T0));  // Emre bana istek attı
        Assert.False(await AcquaintedAsync(emre, ahmet, T0)); // kendi isteğim bir tanışıklık değil
        Assert.False(await AcquaintedAsync(ahmet, can, T0));

        // Engellediğim biri de tanıdığım (tek yön).
        await using (var context = fixture.CreateContext())
        {
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({ahmet}, {can}, {T0})");
        }

        Assert.True(await AcquaintedAsync(ahmet, can, T0));
        Assert.False(await AcquaintedAsync(can, ahmet, T0));
    }

    [Fact]
    public async Task Acquainted_SameMatchRosterInsideTheWindowOnly()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();

        Assert.True(await AcquaintedAsync(scenario.OrganizerId, scenario.PlayerId, TestClock.StartsAt.AddDays(-1)));
        Assert.True(await AcquaintedAsync(scenario.PlayerId, scenario.OrganizerId, TestClock.StartsAt));
        Assert.False(await AcquaintedAsync(scenario.OrganizerId, scenario.PlayerId, TestClock.StartsAt.AddMinutes(1)));
    }

    [Fact]
    public async Task DeletingTheReporter_KeepsTheReport_WithoutAName()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (ahmet, mert) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var report = ReportPolicy.Create(ahmet, mert, ReportReason.Harassment, "not", true, false, 0, T0);
        await using (var context = fixture.CreateContext())
        {
            context.Reports.Add(report);
            await context.SaveChangesAsync();
            Assert.True(await new AccountStore(context).AnonymizeAsync(ahmet, CancellationToken.None));
        }

        await using var reader = fixture.CreateContext();
        var stored = await reader.Reports.SingleAsync(r => r.Id == report.Id);
        Assert.Equal(((Guid?)null, mert, "not"), (stored.ReporterId, stored.ReportedId, stored.Note));
        var listed = (await new ReportStore(reader).ListAsync(openOnly: true, 200, CancellationToken.None)).Single(r => r.Id == report.Id);
        Assert.Null(listed.ReporterName);
    }

    [Fact]
    public async Task Cleanup_DeletesOnlyWhatIsPastItsRetention()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (ahmet, mert, emre) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var oldRejected = FriendshipPolicy.Send(ahmet, mert, Empty, 0, 0, 0, T0.AddDays(-40)).Created!;
        FriendshipPolicy.Reject(oldRejected, mert, T0.AddDays(-31));
        var freshRejected = FriendshipPolicy.Send(emre, mert, Empty, 0, 0, 0, T0.AddDays(-10)).Created!;
        FriendshipPolicy.Reject(freshRejected, mert, T0.AddDays(-29));
        var oldPending = FriendshipPolicy.Send(ahmet, emre, Empty, 0, 0, 0, T0.AddDays(-121)).Created!;
        var oldLink = new FriendLink(ahmet, T0.AddDays(-40)); // 33 gün önce bitti
        var freshLink = new FriendLink(mert, T0.AddDays(-20));
        var oldReport = ReportPolicy.Create(ahmet, mert, ReportReason.Other, null, true, false, 0, T0.AddDays(-181));
        var freshReport = ReportPolicy.Create(emre, mert, ReportReason.Other, null, true, false, 0, T0.AddDays(-179));
        await using (var context = fixture.CreateContext())
        {
            context.AddRange(oldRejected, freshRejected, oldPending, oldLink, freshLink, oldReport, freshReport);
            await context.SaveChangesAsync();
        }

        await using (var context = fixture.CreateContext())
        {
            var handler = new Halisaha.Application.Commands.Friends.CleanUpFriendDataHandler(
                new FriendRepository(context), new ReportStore(context), new SuspensionStore(context), new FixedClock(T0));
            Assert.True(await handler.HandleAsync(CancellationToken.None) >= 4);
        }

        await using var reader = fixture.CreateContext();
        Assert.Equal([freshRejected.Id], await reader.FriendRequests.Where(r => new[] { oldRejected.Id, freshRejected.Id, oldPending.Id }.Contains(r.Id)).Select(r => r.Id).ToListAsync());
        Assert.Equal([freshLink.Id], await reader.FriendLinks.Where(l => l.Id == oldLink.Id || l.Id == freshLink.Id).Select(l => l.Id).ToListAsync());
        Assert.Equal([freshReport.Id], await reader.Reports.Where(r => r.Id == oldReport.Id || r.Id == freshReport.Id).Select(r => r.Id).ToListAsync());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
