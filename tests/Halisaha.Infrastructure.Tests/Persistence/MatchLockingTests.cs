using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Kilit protokolü (Karar 10) gerçek PostgreSQL'de: <see cref="IMatchRepository.GetForUpdateAsync"/> ikinci komutu
/// bekletir ve bekleyen komut kadroyu taze okur; kurallar (transaction şart, ilk okuma olmalı) hızlı hata verir.
/// İstek repository'si de burada: çift geçmişi ve maça bağlı yükleme.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchLockingTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    // ---- kilit ----

    [Fact]
    public async Task SecondCommand_WaitsForTheLock_ThenSeesTheRosterTheFirstOneWrote()
    {
        // Ahmet bir sekmede Mert'i kabul ediyor ve commit etmeden duruyor; ikinci komut aynı maçı istiyor.
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        var firstHoldsTheLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = Task.Run(() => InTransactionAsync(async (matches, requests, ct) =>
        {
            var match = (await matches.GetForUpdateAsync(scenario.MatchId, ct))!;
            var request = RequestPolicy.Apply(match, scenario.PlayerId, [], TestClock.Now);
            requests.Add(request);
            RequestPolicy.Accept(match, request, scenario.OrganizerId, TestClock.Now);
            firstHoldsTheLock.SetResult();
            await releaseFirst.Task; // kilit hâlâ elimizde
        }));
        await firstHoldsTheLock.Task;

        var rosterSeenBySecond = -1;
        var second = Task.Run(() => InTransactionAsync(async (matches, _, ct) =>
            rosterSeenBySecond = (await matches.GetForUpdateAsync(scenario.MatchId, ct))!.Participations.Count));

        await Task.Delay(TimeSpan.FromMilliseconds(500));
        Assert.False(second.IsCompleted, "the second command must wait while the first one holds the lock");

        releaseFirst.SetResult();
        await first;
        await second;

        // Organizatör + Mert. Kilit ve yükleme tek cümlede olsaydı ya da kilit hiç olmasaydı 1 görürdü.
        Assert.Equal(2, rosterSeenBySecond);
    }

    [Fact]
    public async Task TwoUnitsOfWorkInOneScope_EachStartsClean_EvenAfterARollback()
    {
        // Arka plan işleri (MVP açıklama, haftalık maç, hatırlatma) maçları tek scope'ta sırayla işler. Önceki işin izledikleri kalsaydı
        // ikinci kilit "ilk okuma olmalı" hatası alır, geri alınan iptal de ikinci işin SaveChanges'ıyla yazılırdı.
        var (failed, next) = (await _graph.CreateOpenMatchWithOutsiderAsync(), await _graph.CreateOpenMatchWithOutsiderAsync());
        using var scope = _services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            (await matches.GetForUpdateAsync(failed.MatchId, ct))!.Cancel(failed.OrganizerId, TestClock.Now);
            throw new InvalidOperationException("boom");
        }, CancellationToken.None));
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
            (await matches.GetForUpdateAsync(next.MatchId, ct))!.Cancel(next.OrganizerId, TestClock.Now), CancellationToken.None);

        await using var context = fixture.CreateContext();
        Assert.Equal(MatchStatus.Open, (await context.Matches.SingleAsync(m => m.Id == failed.MatchId)).Status);
        Assert.Equal(MatchStatus.Cancelled, (await context.Matches.SingleAsync(m => m.Id == next.MatchId)).Status);
    }

    [Fact]
    public async Task LockedMatch_IsTracked_SoItsChangesAreSavedOnCommit()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();

        await InTransactionAsync(async (matches, _, ct) =>
            (await matches.GetForUpdateAsync(scenario.MatchId, ct))!.Cancel(scenario.OrganizerId, TestClock.Now));

        await using var context = fixture.CreateContext();
        Assert.Equal(MatchStatus.Cancelled, (await context.Matches.SingleAsync(m => m.Id == scenario.MatchId)).Status);
    }

    [Fact]
    public async Task APlayerLeavingTheRoster_DeletesTheirParticipationRow()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        var requestId = await SendAsync(scenario.MatchId, m => RequestPolicy.Apply(m, scenario.PlayerId, [], TestClock.Now));
        await InTransactionAsync(async (matches, requests, ct) => RequestPolicy.Accept(
            (await matches.GetForUpdateAsync(scenario.MatchId, ct))!, (await requests.GetAsync(requestId, scenario.MatchId, ct))!,
            scenario.OrganizerId, TestClock.Now));

        // Koleksiyondan çıkarılan katılım, zorunlu ilişki olduğu için EF'te silinir (orphan): ayrıca Remove çağrılmaz.
        await InTransactionAsync(async (matches, _, ct) =>
            (await matches.GetForUpdateAsync(scenario.MatchId, ct))!.Withdraw(scenario.PlayerId, TestClock.Now));

        await using var context = fixture.CreateContext();
        Assert.Equal([scenario.OrganizerId],
            await context.Set<MatchParticipation>().Where(p => p.MatchId == scenario.MatchId).Select(p => p.PlayerId).ToListAsync());
    }

    [Fact]
    public async Task UnknownMatch_IsNull()
    {
        await InTransactionAsync(async (matches, _, ct) => Assert.Null(await matches.GetForUpdateAsync(Guid.NewGuid(), ct)));
    }

    [Fact]
    public async Task OutsideATransaction_FailsFast()
    {
        using var scope = _services.CreateScope();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            matches.GetForUpdateAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Contains("open transaction", exception.Message);
    }

    [Fact]
    public async Task AfterAnotherRead_FailsFast_BecauseThatReadHappenedBeforeTheLock()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        using var scope = _services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();
        var requests = scope.ServiceProvider.GetRequiredService<IMatchRequestRepository>();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            requests.Add(RequestPolicy.Apply(
                await GraphBuilder.LoadMatchWithRosterAsync(scope.ServiceProvider.GetRequiredService<Halisaha.Infrastructure.Persistence.HalisahaDbContext>(), scenario.MatchId),
                scenario.PlayerId, [], TestClock.Now));
            await matches.GetForUpdateAsync(scenario.MatchId, ct);
        }, CancellationToken.None));
        Assert.Contains("first read", exception.Message);
    }

    // ---- istekler ----

    [Fact]
    public async Task PairHistory_HoldsEveryRequestOfThisMatchAndPlayer_AndNothingElse()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        var other = await _graph.CreateOpenMatchWithOutsiderAsync();

        // Mert başvurur, Ahmet reddeder; sonra Ahmet Mert'i davet eder (ters yön serbest).
        var application = await SendAsync(scenario.MatchId, m => RequestPolicy.Apply(m, scenario.PlayerId, [], TestClock.Now));
        await InTransactionAsync(async (matches, requests, ct) =>
        {
            var match = (await matches.GetForUpdateAsync(scenario.MatchId, ct))!;
            RequestPolicy.Reject(match, (await requests.GetAsync(application, scenario.MatchId, ct))!, scenario.OrganizerId, TestClock.Now);
        });
        var invitation = await SendAsync(scenario.MatchId, m => RequestPolicy.Invite(
            m, scenario.OrganizerId, scenario.PlayerId, [], 0, TestClock.Now));
        await SendAsync(other.MatchId, m => RequestPolicy.Apply(m, scenario.PlayerId, [], TestClock.Now)); // başka maç
        await SendAsync(scenario.MatchId, m => RequestPolicy.Apply(m, other.PlayerId, [], TestClock.Now));   // başka oyuncu

        IReadOnlyList<MatchRequest> history = [];
        await InTransactionAsync(async (matches, requests, ct) =>
        {
            await matches.GetForUpdateAsync(scenario.MatchId, ct);
            history = await requests.GetPairHistoryAsync(scenario.MatchId, scenario.PlayerId, ct);
        });

        Assert.Equal(
            [(application, RequestType.Application, RequestStatus.Rejected), (invitation, RequestType.Invitation, RequestStatus.Pending)],
            history.OrderBy(r => r.Type).Select(r => (r.Id, r.Type, r.Status)));
    }

    [Fact]
    public async Task Get_FindsARequestOnlyUnderItsOwnMatch()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        var other = await _graph.CreateOpenMatchWithOutsiderAsync();
        var requestId = await SendAsync(scenario.MatchId, m => RequestPolicy.Apply(m, scenario.PlayerId, [], TestClock.Now));

        await InTransactionAsync(async (_, requests, ct) =>
        {
            Assert.NotNull(await requests.GetAsync(requestId, scenario.MatchId, ct));
            Assert.Null(await requests.GetAsync(requestId, other.MatchId, ct)); // URL'de başka maçın Id'si
            Assert.Null(await requests.GetAsync(Guid.NewGuid(), scenario.MatchId, ct));
        });
    }

    // ---- yardımcılar ----

    private async Task<Guid> SendAsync(Guid matchId, Func<Match, MatchRequest> send)
    {
        var id = Guid.Empty;
        await InTransactionAsync(async (matches, requests, ct) =>
        {
            var request = send((await matches.GetForUpdateAsync(matchId, ct))!);
            requests.Add(request);
            id = request.Id;
        });
        return id;
    }

    private async Task InTransactionAsync(Func<IMatchRepository, IMatchRequestRepository, CancellationToken, Task> work)
    {
        using var scope = _services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();
        var requests = scope.ServiceProvider.GetRequiredService<IMatchRequestRepository>();
        await unitOfWork.ExecuteInTransactionAsync(ct => work(matches, requests, ct), CancellationToken.None);
    }
}
