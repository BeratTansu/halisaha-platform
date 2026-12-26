using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Commands.Admin;
using Halisaha.Application.Commands.Squads;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Authentication.RefreshTokens;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Persistence.Repositories;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26 Parti 2 gerçek PostgreSQL'de: profil kilidinin dört durumu ve koruması, askıya alınacak kişinin özeti, askı komutunun
/// uygulamanın kendi kayıtlarıyla baştan sona çalışması (maç iptali ve bildirimi, bildirimlerin incelenmesi, oturumların bitmesi).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SuspensionStoreTests(PostgresFixture fixture) : IDisposable
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);
    private readonly ServiceProvider _services = InfrastructureServices.Build(
        fixture, s => s.AddSingleton<TimeProvider>(new SettableClock(TestClock.Now)));

    private readonly RecordingMailer _mailer = new();

    public void Dispose() => _services.Dispose();

    private sealed class RecordingMailer : Halisaha.Application.Abstractions.Email.ISuspensionMailer
    {
        public List<(string Email, Halisaha.Application.Abstractions.Email.SuspensionMail Mail)> Sent { get; } = [];

        public void Send(Halisaha.Application.Abstractions.Email.SuspensionContact contact, Halisaha.Application.Abstractions.Email.SuspensionMail mail) =>
            Sent.Add((contact.Email, mail));
    }

    private async Task<ProfileLockState> LockAsync(Guid userId)
    {
        await using var context = fixture.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        return await new PlayerProfileRepository(context).LockAsync(userId, CancellationToken.None);
    }

    [Fact]
    public async Task Lock_TellsTheFourStates()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (active, suspended, deleted) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        await using (var context = fixture.CreateContext())
        {
            await context.PlayerProfiles.Where(p => p.UserId == suspended).ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, T0));
            await context.PlayerProfiles.Where(p => p.UserId == deleted).ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedAt, T0));
        }

        Assert.Equal(
            (ProfileLockState.Active, ProfileLockState.Suspended, ProfileLockState.Deleted, ProfileLockState.Missing),
            (await LockAsync(active), await LockAsync(suspended), await LockAsync(deleted), await LockAsync(Guid.NewGuid())));
    }

    [Fact]
    public async Task Lock_IsRefused_OutsideATransaction_OrAfterAnotherRead()
    {
        var player = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());
        await using var context = fixture.CreateContext();
        var repository = new PlayerProfileRepository(context);

        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.LockAsync(player, CancellationToken.None));
        await using var transaction = await context.Database.BeginTransactionAsync();
        await repository.GetAsync(player, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => repository.LockAsync(player, CancellationToken.None));
    }

    [Fact]
    public async Task Subject_HasTheFullName_TheState_AndOnlyOpenReports()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (mert, emre, ahmet) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var reviewed = ReportPolicy.Create(ahmet, mert, ReportReason.NoShow, null, true, false, 0, T0);
        reviewed.MarkReviewed(ahmet, T0);
        await using (var context = fixture.CreateContext())
        {
            context.Reports.AddRange(
                ReportPolicy.Create(emre, mert, ReportReason.Harassment, null, true, false, 0, T0),
                reviewed,
                ReportPolicy.Create(mert, emre, ReportReason.Other, null, true, false, 0, T0));
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var store = new SuspensionStore(reader);
        Assert.Equal(new SuspensionSubject(mert, "Test Oyuncu", false, false, 1), await store.GetSubjectAsync(mert, CancellationToken.None));
        Assert.Null(await store.GetSubjectAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task SuspendUser_EndToEnd_CancelsHisMatch_NotifiesTheRoster_ReviewsReports_AndEndsSessions()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var (admin, mert, emre) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var matchId = await _graph.CreateOpenMatchAsync(mert, venueId);
        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
            var request = RequestPolicy.Apply(match, emre, [], T0);
            context.MatchRequests.Add(request);
            RequestPolicy.Accept(match, request, mert, T0);
            context.Reports.Add(ReportPolicy.Create(emre, mert, ReportReason.Harassment, "Küfür.", true, false, 0, T0));
            await context.SaveChangesAsync();
        }

        using (var scope = _services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(
                ct => scope.ServiceProvider.GetRequiredService<IRefreshTokenStore>().StartSessionAsync(mert, ct), CancellationToken.None);
        }

        SuspendUserResult result;
        using (var scope = _services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            result = await new SuspendUserHandler(
                    sp.GetRequiredService<IPlayerProfileRepository>(), sp.GetRequiredService<IAccountDeletionQueries>(),
                    sp.GetRequiredService<IMatchRepository>(), sp.GetRequiredService<IMatchRequestRepository>(),
                    sp.GetRequiredService<IReportStore>(), sp.GetRequiredService<ISuspensionStore>(),
                    sp.GetRequiredService<IRefreshTokenStore>(), _mailer, sp.GetRequiredService<IUnitOfWork>(), sp.GetRequiredService<TimeProvider>(),
                    sp.GetRequiredService<IAdminActionLog>(), new SquadDepartures(sp.GetRequiredService<ISquadRepository>()))
                .HandleAsync(new SuspendUserCommand(admin, mert, "Küfür, bir bildirim."), CancellationToken.None);
        }

        Assert.Equal(new SuspendUserResult(1, 0, 1), result);
        await using var reader = fixture.CreateContext();
        Assert.Equal(MatchStatus.Cancelled, (await reader.Matches.SingleAsync(m => m.Id == matchId)).Status);
        Assert.True(await reader.Notifications.AnyAsync(n => n.RecipientUserId == emre && n.MatchId == matchId && n.Type == NotificationType.MatchCancelled));
        Assert.Equal(T0, (await reader.PlayerProfiles.SingleAsync(p => p.UserId == mert)).SuspendedAt);
        Assert.True(await reader.Reports.Where(r => r.ReportedId == mert).AllAsync(r => r.ReviewedById == admin));
        Assert.False(await reader.Set<RefreshTokenFamily>().AnyAsync(f => f.UserId == mert && f.RevokedAt == null));
        Assert.Equal(1, await reader.Suspensions.CountAsync(s => s.UserId == mert && s.LiftedAt == null));
        Assert.Equal([($"{mert:N}@test.local", Halisaha.Application.Abstractions.Email.SuspensionMail.Suspended)], _mailer.Sent);
    }

    [Fact]
    public async Task ListActive_ShowsOnlyOpenOnes_NewestFirst_WithNames()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (admin, mert, emre, can) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId),
            await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var report = ReportPolicy.Create(emre, mert, ReportReason.Harassment, null, true, false, 0, T0);
        var older = SuspensionPolicy.Suspend(new Domain.Entities.PlayerProfile(mert, Position.Forward, districtId), admin, "Küfür.", [report], T0.AddHours(1));
        var newer = SuspensionPolicy.Suspend(new Domain.Entities.PlayerProfile(emre, Position.Forward, districtId), admin, "Sahte.", [], T0.AddHours(2));
        var canProfile = new Domain.Entities.PlayerProfile(can, Position.Forward, districtId);
        var lifted = SuspensionPolicy.Suspend(canProfile, admin, "Yanlışlık.", [], T0);
        SuspensionPolicy.Lift(canProfile, lifted, admin, T0.AddHours(3));
        await using (var context = fixture.CreateContext())
        {
            context.AddRange(report, older, newer, lifted);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        var listed = (await new SuspensionStore(reader).ListActiveAsync(1000, CancellationToken.None))
            .Where(s => s.UserId == mert || s.UserId == emre || s.UserId == can).ToList();

        Assert.Equal(
            [new(emre, "Test Oyuncu", T0.AddHours(2), "Test Oyuncu", "Sahte.", 0), new(mert, "Test Oyuncu", T0.AddHours(1), "Test Oyuncu", "Küfür.", 1)],
            listed);
        Assert.Equal(older.Id, (await new SuspensionStore(reader).GetActiveAsync(mert, CancellationToken.None))!.Id);
        Assert.Null(await new SuspensionStore(reader).GetActiveAsync(can, CancellationToken.None));
    }

    [Fact]
    public async Task Cleanup_KeepsTheBasisOfALiveRecord_AndDeletesItOnceTheRecordIsGone()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (admin, mert, emre, can) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId),
            await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var basis = ReportPolicy.Create(emre, mert, ReportReason.Harassment, null, true, false, 0, T0.AddDays(-400));
        var unrelated = ReportPolicy.Create(emre, can, ReportReason.Other, null, true, false, 0, T0.AddDays(-400));
        var mertProfile = new Domain.Entities.PlayerProfile(mert, Position.Forward, districtId);
        var oldRecord = SuspensionPolicy.Suspend(mertProfile, admin, "Eski.", [basis], T0.AddDays(-399));
        SuspensionPolicy.Lift(mertProfile, oldRecord, admin, T0.AddDays(-366));
        var canProfile = new Domain.Entities.PlayerProfile(can, Position.Forward, districtId);
        var recentlyLifted = SuspensionPolicy.Suspend(canProfile, admin, "Yeni.", [], T0.AddDays(-10));
        SuspensionPolicy.Lift(canProfile, recentlyLifted, admin, T0.AddDays(-364));
        await using (var context = fixture.CreateContext())
        {
            context.AddRange(basis, unrelated, oldRecord, recentlyLifted);
            await context.SaveChangesAsync();
        }

        // Önce: askı kaydı yaşıyor gibi (temizlik saati kaydın silinmesinden önce), bildirim 180 günü geçse de kalır.
        await using (var context = fixture.CreateContext())
        {
            await new ReportStore(context).DeleteOlderThanAsync(T0 - ReportPolicy.Retention, CancellationToken.None);
        }

        await using (var reader = fixture.CreateContext())
        {
            Assert.True(await reader.Reports.AnyAsync(r => r.Id == basis.Id));
            Assert.False(await reader.Reports.AnyAsync(r => r.Id == unrelated.Id));
        }

        await using (var context = fixture.CreateContext())
        {
            await new Halisaha.Application.Commands.Friends.CleanUpFriendDataHandler(
                new FriendRepository(context), new ReportStore(context), new SuspensionStore(context), new SettableClock(T0)).HandleAsync(CancellationToken.None);
        }

        await using var after = fixture.CreateContext();
        Assert.False(await after.Suspensions.AnyAsync(s => s.Id == oldRecord.Id));
        Assert.True(await after.Suspensions.AnyAsync(s => s.Id == recentlyLifted.Id));
        Assert.False(await after.Reports.AnyAsync(r => r.Id == basis.Id));
    }

    [Fact]
    public async Task LiftSuspension_EndToEnd_BringsThePlayerBack()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (admin, mert) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        await using (var context = fixture.CreateContext())
        {
            var profile = await context.PlayerProfiles.SingleAsync(p => p.UserId == mert);
            context.Suspensions.Add(SuspensionPolicy.Suspend(profile, admin, "x", [], T0));
            await context.SaveChangesAsync();
        }

        using (var scope = _services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            await new LiftSuspensionHandler(sp.GetRequiredService<IPlayerProfileRepository>(), sp.GetRequiredService<ISuspensionStore>(), _mailer,
                    sp.GetRequiredService<IUnitOfWork>(), sp.GetRequiredService<TimeProvider>(),
                    sp.GetRequiredService<IAdminActionLog>())
                .HandleAsync(new LiftSuspensionCommand(admin, mert), CancellationToken.None);
        }

        await using var reader = fixture.CreateContext();
        Assert.Null((await reader.PlayerProfiles.SingleAsync(p => p.UserId == mert)).SuspendedAt);
        Assert.Equal((DateTimeOffset?)T0, (await reader.Suspensions.SingleAsync(s => s.UserId == mert)).LiftedAt);
        Assert.True(await reader.ActivePlayerProfiles.AnyAsync(p => p.UserId == mert));
        Assert.Equal([($"{mert:N}@test.local", Halisaha.Application.Abstractions.Email.SuspensionMail.Lifted)], _mailer.Sent);
    }

    [Fact]
    public async Task ASecondSuspension_Is409_AfterTheLock()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (admin, mert) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));

        async Task SuspendAsync()
        {
            using var scope = _services.CreateScope();
            var sp = scope.ServiceProvider;
            await new SuspendUserHandler(
                    sp.GetRequiredService<IPlayerProfileRepository>(), sp.GetRequiredService<IAccountDeletionQueries>(),
                    sp.GetRequiredService<IMatchRepository>(), sp.GetRequiredService<IMatchRequestRepository>(),
                    sp.GetRequiredService<IReportStore>(), sp.GetRequiredService<ISuspensionStore>(),
                    sp.GetRequiredService<IRefreshTokenStore>(), _mailer, sp.GetRequiredService<IUnitOfWork>(), sp.GetRequiredService<TimeProvider>(),
                    sp.GetRequiredService<IAdminActionLog>(), new SquadDepartures(sp.GetRequiredService<ISquadRepository>()))
                .HandleAsync(new SuspendUserCommand(admin, mert, "x"), CancellationToken.None);
        }

        await SuspendAsync();
        var error = await Assert.ThrowsAsync<DomainException>(SuspendAsync);

        Assert.Equal("suspension.already_active", error.Code);
    }
}
