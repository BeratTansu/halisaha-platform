using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilimin asıl iddiası gerçek PostgreSQL'de: son boş yere aynı anda iki kabul. Birincisi commit etmeden bekletilir,
/// böylece yarış şansa bırakılmaz: kilit yoksa ikincisi beklemeden geçer ve kadro kapasiteyi aşar (sabotajla
/// gösterildi). Kadronun unique index'i (MatchId, PlayerId) bunu durduramaz: iki farklı oyuncu.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchConcurrencyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task TwoAcceptsForTheLastSpot_OneWins_TheOtherSeesAFullMatch_AndTheRosterNeverOverflows()
    {
        // 2 kişilik maç: Ahmet + 1 boş yer. Mert ve Emre başvurmuş.
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var emre = await _graph.CreatePlayerAsync(districtId);
        var match = Match.Create(ahmet, await _graph.CreateVenueAsync(districtId), MatchType.Mixed, TestClock.StartsAt, 2, 0, null, TestClock.Now);
        await using (var context = fixture.CreateContext())
        {
            context.Matches.Add(match);
            await context.SaveChangesAsync();
        }

        var mertsRequest = await ApplyAsync(match.Id, mert);
        var emresRequest = await ApplyAsync(match.Id, emre);

        var firstAccepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // 1. sekme: Mert'i kabul eder, commit etmeden durur.
        var first = Task.Run(() => InTransactionAsync(async (matches, requests, ct) =>
        {
            var locked = (await matches.GetForUpdateAsync(match.Id, ct))!;
            RequestPolicy.Accept(locked, (await requests.GetAsync(mertsRequest, match.Id, ct))!, ahmet, TestClock.Now);
            firstAccepted.SetResult();
            await releaseFirst.Task;
        }));
        await firstAccepted.Task;

        // 2. sekme: aynı anda Emre'yi kabul etmeye çalışır.
        var second = Task.Run(() => InTransactionAsync(async (matches, requests, ct) =>
        {
            var locked = (await matches.GetForUpdateAsync(match.Id, ct))!;
            RequestPolicy.Accept(locked, (await requests.GetAsync(emresRequest, match.Id, ct))!, ahmet, TestClock.Now);
        }));

        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(second.IsCompleted, "the second accept must wait for the first one's lock");

        releaseFirst.SetResult();
        await first;
        var exception = await Assert.ThrowsAsync<DomainException>(() => second);

        Assert.Equal("match.full", exception.Code);
        await using var check = fixture.CreateContext();
        var roster = await check.Set<MatchParticipation>().Where(p => p.MatchId == match.Id).Select(p => p.PlayerId).ToListAsync();
        // İki taraf da sıralanır: Guid'ler her çalıştırmada rastgele, elle yazılmış bir sıra yarı yarıya tutardı.
        Assert.Equal(new[] { ahmet, mert }.Order(), roster.Order());
        Assert.Equal(RequestStatus.Accepted, (await check.MatchRequests.SingleAsync(r => r.Id == mertsRequest)).Status);
        Assert.Equal(RequestStatus.Pending, (await check.MatchRequests.SingleAsync(r => r.Id == emresRequest)).Status);
    }

    private async Task<Guid> ApplyAsync(Guid matchId, Guid playerId)
    {
        var id = Guid.Empty;
        await InTransactionAsync(async (matches, requests, ct) =>
        {
            var request = RequestPolicy.Apply((await matches.GetForUpdateAsync(matchId, ct))!, playerId, [], TestClock.Now);
            requests.Add(request);
            id = request.Id;
        });
        return id;
    }

    private async Task InTransactionAsync(Func<IMatchRepository, IMatchRequestRepository, CancellationToken, Task> work)
    {
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct => work(
            scope.ServiceProvider.GetRequiredService<IMatchRepository>(),
            scope.ServiceProvider.GetRequiredService<IMatchRequestRepository>(), ct), CancellationToken.None);
    }
}
