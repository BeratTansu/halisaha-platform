using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>Karar 42: takımın gerçek veritabanında gidip gelmesi, kilit, saklama temizliği ve kolon varsayılanı.</summary>
[Collection(PostgresCollection.Name)]
public class SquadPersistenceTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);
    private readonly ListLogger<UnitOfWork> _logger = new();

    private async Task<(Squad Squad, Guid Ahmet, Guid Mert, int DistrictId)> SaveSquadAsync()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await _graph.CreatePlayerAsync(districtId);
        var mert = await _graph.CreatePlayerAsync(districtId);
        var squad = Squad.Create(ahmet, "Yurt Spor", districtId, JerseyColor.White, Tempo.Balanced, 0, 0, T0);
        squad.JoinByLink(new SquadLink(squad.Id, T0), mert, 0, false, T0.AddMinutes(1));
        await using var context = fixture.CreateContext();
        context.Squads.Add(squad);
        await context.SaveChangesAsync();
        return (squad, ahmet, mert, districtId);
    }

    [Fact]
    public async Task ACaptaincy_IsHandedOver_InOneSave_AndTheNewCaptainIsTold()
    {
        var (squad, ahmet, mert, _) = await SaveSquadAsync();
        await using (var context = fixture.CreateContext())
        {
            (await new SquadRepository(context).GetAsync(squad.Id, CancellationToken.None))!.Transfer(ahmet, mert, 0, T0);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var saved = (await new SquadRepository(reader).GetAsync(squad.Id, CancellationToken.None))!;
        Assert.Equal((mert, SquadRole.Deputy, Tempo.Balanced), (saved.CaptainId, saved.MemberOf(ahmet)!.Role, saved.Tempo));
        var told = await reader.Notifications.SingleAsync(n => n.RecipientUserId == mert && n.Type == NotificationType.SquadCaptaincyReceived);
        Assert.Equal((squad.Id, null), (told.SquadId, told.MatchId));
        Assert.Equal((1, 1), await new SquadRepository(reader).CountOfAsync(mert, CancellationToken.None));
    }

    [Fact]
    public async Task ATeamMatch_StaysUnlisted_AndAnOrdinaryMatchListed()
    {
        var (squad, ahmet, mert, districtId) = await SaveSquadAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var ours = Match.Create(ahmet, venueId, MatchType.WithOpponent, T0.AddDays(2), 7, 0, null, T0);
        SquadRosters.Open(ours, squad, [ahmet, mert], T0);
        var other = Match.Create(ahmet, venueId, MatchType.Mixed, T0.AddDays(3), 14, 0, null, T0);
        await using (var context = fixture.CreateContext())
        {
            context.Matches.AddRange(ours, other);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        // "yanlış" CLR varsayılanıdır: sentinel ayarı olmasaydı EF onu yazmaz, kolonun "doğru"su kalırdı.
        Assert.False((await reader.Matches.SingleAsync(m => m.Id == ours.Id)).IsListed);
        Assert.True((await reader.Matches.SingleAsync(m => m.Id == other.Id)).IsListed);

        var squads = new SquadRepository(reader);
        var gap = SquadRosters.MinGap;
        Assert.True(await squads.HasMatchNearAsync(squad.Id, ours.StartsAt.AddHours(2).AddMinutes(-1), gap, null, CancellationToken.None));
        Assert.False(await squads.HasMatchNearAsync(squad.Id, ours.StartsAt.AddHours(2), gap, null, CancellationToken.None));
        Assert.False(await squads.HasMatchNearAsync(squad.Id, ours.StartsAt, gap, ours.Id, CancellationToken.None));
        Assert.Equal([ours.Id], await squads.ListUpcomingMatchIdsAsync(squad.Id, ahmet, T0, CancellationToken.None));
        Assert.Empty(await squads.ListUpcomingMatchIdsAsync(squad.Id, mert, T0, CancellationToken.None));
    }

    [Fact]
    public async Task TheLock_NeedsATransaction_AndNothingLoaded()
    {
        var (squad, _, _, _) = await SaveSquadAsync();
        await using var context = fixture.CreateContext();
        var squads = new SquadRepository(context);
        await Assert.ThrowsAsync<InvalidOperationException>(() => squads.LockAsync([squad.Id], CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new UnitOfWork(context, _logger).ExecuteInTransactionAsync(async ct =>
        {
            await squads.GetAsync(squad.Id, ct);
            await squads.LockAsync([squad.Id], ct);
        }, CancellationToken.None));
    }

    [Fact]
    public async Task ASecondOpenInvitation_IsTranslated()
    {
        var (squad, ahmet, _, districtId) = await SaveSquadAsync();
        var emre = await _graph.CreatePlayerAsync(districtId);
        await using var context = fixture.CreateContext();

        var error = await Assert.ThrowsAsync<DomainException>(() => new UnitOfWork(context, _logger).ExecuteInTransactionAsync(_ =>
        {
            context.AddRange(
                SquadInvitation.Send(squad, ahmet, emre, [], false, T0), SquadInvitation.Send(squad, ahmet, emre, [], false, T0));
            return Task.CompletedTask;
        }, CancellationToken.None));

        Assert.Equal("squad.invitation_pending", error.Code);
    }

    [Fact]
    public async Task Applications_OneOpenPerTeam_AndEndedOnesAreDeleted()
    {
        var (squad, ahmet, _, districtId) = await SaveSquadAsync();
        squad.SeekPlayers(ahmet, PositionSet.Goalkeeper | PositionSet.Forward, T0);
        var (emre, can) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var clean = new ApplicantFacts(0, 0, false, false);
        var rejected = SquadApplication.Send(squad, can, [], clean, T0);
        rejected.Reject(squad, ahmet, T0);
        squad.TakeNotifications();
        await using (var context = fixture.CreateContext())
        {
            context.Update(squad);
            context.AddRange(SquadApplication.Send(squad, emre, [], clean, T0), rejected);
            await context.SaveChangesAsync();
        }

        Assert.Equal("squad.application_pending", (await Assert.ThrowsAsync<DomainException>(SaveSecondAsync)).Code);

        async Task SaveSecondAsync()
        {
            await using var context = fixture.CreateContext();
            await new UnitOfWork(context, _logger).ExecuteInTransactionAsync(_ =>
            {
                context.Add(SquadApplication.Send(squad, emre, [], clean, T0));
                return Task.CompletedTask;
            }, CancellationToken.None);
        }

        async Task<int> LeftAsync(DateTimeOffset now)
        {
            await using var context = fixture.CreateContext();
            await new SquadRepository(context).DeleteEndedApplicationsAsync(squad.Id, null, now, CancellationToken.None);
            return await context.SquadApplications.CountAsync(a => a.SquadId == squad.Id);
        }

        Assert.Equal((2, 1, 1, 0), (
            await LeftAsync(T0.AddDays(14).AddMinutes(-1)), await LeftAsync(T0.AddDays(14)), await LeftAsync(T0.AddDays(30).AddMinutes(-1)),
            await LeftAsync(T0.AddDays(30))));
    }

    [Fact]
    public async Task Cleanup_DeletesOnlyWhatIsPastItsRetention()
    {
        var (squad, ahmet, mert, districtId) = await SaveSquadAsync();
        var emre = await _graph.CreatePlayerAsync(districtId);
        var venueId = await _graph.CreateVenueAsync(districtId);
        var match = Match.Create(ahmet, venueId, MatchType.WithOpponent, T0.AddDays(1), 7, 0, null, T0);
        SquadRosters.Open(match, squad, [], T0);
        await using (var context = fixture.CreateContext())
        {
            context.Matches.Add(match);
            context.Add(SquadRosters.Answer(match, squad, mert, null, true, T0));
            context.Add(new SquadLink(squad.Id, T0));
            context.Add(SquadInvitation.Send(squad, ahmet, emre, [], false, T0));
            context.Add(SquadReport.Create(squad, mert, null, false, 0, T0));
            await context.SaveChangesAsync();
        }

        async Task<(int, int, int, int)> LeftAsync(DateTimeOffset now)
        {
            await using var context = fixture.CreateContext();
            await new SquadRepository(context).DeleteObsoleteAsync(
                now - SquadAnswer.Retention, now - SquadInvitation.Lifetime, now - ReportPolicy.Retention, CancellationToken.None);
            return (await context.SquadAnswers.CountAsync(a => a.MatchId == match.Id), await context.SquadLinks.CountAsync(l => l.SquadId == squad.Id),
                await context.SquadInvitations.CountAsync(i => i.SquadId == squad.Id), await context.SquadReports.CountAsync(r => r.SquadId == squad.Id));
        }

        Assert.Equal((1, 1, 1, 1), await LeftAsync(T0.AddDays(29)));
        Assert.Equal((0, 0, 0, 1), await LeftAsync(T0.AddDays(38)));
        Assert.Equal((0, 0, 0, 0), await LeftAsync(T0.AddDays(181)));
    }
}
