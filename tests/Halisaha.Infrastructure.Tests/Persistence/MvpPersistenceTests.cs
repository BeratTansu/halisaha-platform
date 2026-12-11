using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence.Queries;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 22 (N22-8) gerçek PostgreSQL'de: oylar, tek oy indeksi, açıklanan sonuç (satırlar + aktörsüz bildirim), açıklanacak
/// maçların sorgusu, maç ve MVP sayısı (profil ve kadro; kadroda yalnızca tercih açıksa) ve hesap silinince oyların gitmesi.
/// Ahmet organizatör; Mert, Emre, Can geldi; adsız bir +1.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MvpPersistenceTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    private async Task<(Guid MatchId, Guid Ahmet, Guid Mert, Guid Emre, Guid Can)> PlayedAsync()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var (ahmet, mert, emre, can) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId),
            await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var match = Match.Create(ahmet, venueId, MatchType.Mixed, TestClock.StartsAt, 10, 1, null, TestClock.Now);
        var requests = new List<MatchRequest>();
        foreach (var player in new[] { mert, emre, can })
        {
            var request = RequestPolicy.Apply(match, player, [], TestClock.Now);
            RequestPolicy.Accept(match, request, ahmet, TestClock.Now);
            requests.Add(request);
        }

        match.Complete(ahmet, TestClock.CompletedAt);
        foreach (var player in new[] { mert, emre, can })
        {
            match.RecordAttendance(ahmet, player, Attendance.Present, TestClock.CompletedAt);
        }

        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        context.MatchRequests.AddRange(requests);
        await context.SaveChangesAsync();
        return (match.Id, ahmet, mert, emre, can);
    }

    /// <summary>Oyu domain'den geçirip kaydeder ve sonucu açıklamayı dener (handler'ın yaptığı, kilitsiz).</summary>
    private async Task VoteAsync(Guid matchId, Guid voter, MvpCandidate candidate, DateTimeOffset at)
    {
        await using var context = fixture.CreateContext();
        var repository = new MvpVoteRepository(context);
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        var votes = await repository.GetForMatchAsync(matchId, CancellationToken.None);
        var vote = MvpPolicy.Vote(match, voter, candidate, votes, at);
        repository.Add(vote);
        match.RevealMvp([.. votes, vote], at);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task TheLastVote_StoresTheResult_AndANotificationWithoutAnActor()
    {
        var (matchId, ahmet, mert, emre, can) = await PlayedAsync();
        var at = TestClock.CompletedAt.AddHours(1);
        await VoteAsync(matchId, ahmet, new(emre, null), at);
        await VoteAsync(matchId, mert, new(emre, null), at);
        await VoteAsync(matchId, emre, new(mert, null), at);
        await VoteAsync(matchId, can, new(emre, null), at);

        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        Assert.Equal(at, match.MvpRevealedAt);
        Assert.Equal(emre, Assert.Single(match.Mvps).PlayerId);
        var list = await new NotificationStore(context).ListAsync(emre, at.AddDays(-1), 50, CancellationToken.None);
        var told = Assert.Single(list, n => n.Type == NotificationType.MvpAwarded);
        Assert.Null(told.ActorName);

        using var scope = _services.CreateScope();
        var detail = await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetAsync(matchId, mert, CancellationToken.None);
        Assert.Equal(at, detail!.MvpRevealedAt);
        Assert.Equal(("Test O.", false), (Assert.Single(detail.MvpWinners).DisplayName, detail.MvpWinners[0].IsGuest));
    }

    [Fact]
    public async Task ASecondVoteByTheSamePlayer_IsRejectedByTheIndex()
    {
        var (matchId, _, mert, emre, can) = await PlayedAsync();
        await VoteAsync(matchId, mert, new(emre, null), TestClock.CompletedAt);

        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        context.MvpVotes.Add(MvpPolicy.Vote(match, mert, new(can, null), [], TestClock.CompletedAt)); // yarış: boş geçmiş

        await DbAssert.ThrowsUniqueViolationAsync(() => context.SaveChangesAsync(), "IX_MvpVotes_MatchId_VoterId");
    }

    [Fact]
    public async Task DueForReveal_OnlyCompletedUnrevealedMatchesWithAVote_PastTheCutoff()
    {
        var (withVote, _, mert, emre, _) = await PlayedAsync();
        var (withoutVote, _, _, _, _) = await PlayedAsync();
        await VoteAsync(withVote, mert, new(emre, null), TestClock.CompletedAt);

        await using var context = fixture.CreateContext();
        var repository = new MvpVoteRepository(context);
        var due = await repository.GetMatchesDueForRevealAsync(TestClock.CompletedAt.AddSeconds(1), CancellationToken.None);
        var tooEarly = await repository.GetMatchesDueForRevealAsync(TestClock.CompletedAt, CancellationToken.None);

        Assert.Contains(withVote, due);
        Assert.DoesNotContain(withoutVote, due);
        Assert.DoesNotContain(withVote, tooEarly);
    }

    [Fact]
    public async Task TheMatchRecord_CountsPresentCompletedMatchesAndMvps_AndTheRosterShowsItOnlyWhenChosen()
    {
        var (matchId, ahmet, mert, emre, can) = await PlayedAsync();
        var at = TestClock.CompletedAt.AddHours(1);
        foreach (var (voter, candidate) in new[] { (ahmet, emre), (mert, emre), (emre, mert), (can, emre) })
        {
            await VoteAsync(matchId, voter, new(candidate, null), at);
        }

        await using (var context = fixture.CreateContext())
        {
            var profile = await context.PlayerProfiles.SingleAsync(p => p.UserId == emre);
            profile.SetMatchRecordVisibility(true);
            await context.SaveChangesAsync();
        }

        using var scope = _services.CreateScope();
        var me = await scope.ServiceProvider.GetRequiredService<IUserQueries>().GetMeAsync(emre, CancellationToken.None);
        Assert.Equal(new Halisaha.Application.Queries.GetMe.MatchRecordSummary(true, 1, 1), me!.Profile!.MatchRecord);

        var roster = await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetRosterAsync(matchId, mert, at, CancellationToken.None);
        var records = roster!.Players.Select(p => p.Record).ToList();
        Assert.Single(records, r => r is not null);
        Assert.Contains(new Halisaha.Application.Queries.Matches.RosterRecordResult(1, 1), records);
    }

    [Fact]
    public async Task DeletingTheVotersAccount_DeletesHisVotes_TheAnnouncedResultStays()
    {
        var (matchId, ahmet, mert, emre, can) = await PlayedAsync();
        var at = TestClock.CompletedAt.AddHours(1);
        foreach (var (voter, candidate) in new[] { (ahmet, emre), (mert, emre), (emre, mert), (can, emre) })
        {
            await VoteAsync(matchId, voter, new(candidate, null), at);
        }

        await using (var context = fixture.CreateContext())
        {
            Assert.True(await new AccountStore(context).AnonymizeAsync(mert, CancellationToken.None));
        }

        await using var check = fixture.CreateContext();
        Assert.Equal(3, await check.MvpVotes.CountAsync(v => v.MatchId == matchId));
        Assert.DoesNotContain(await check.MvpVotes.Where(v => v.MatchId == matchId).Select(v => v.VoterId).ToListAsync(), id => id == mert);
        Assert.Single((await GraphBuilder.LoadMatchWithRosterAsync(check, matchId)).Mvps);
    }
}
