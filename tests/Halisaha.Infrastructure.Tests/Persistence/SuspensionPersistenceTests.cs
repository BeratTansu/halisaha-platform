using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Persistence;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 26 Parti 2, askı tablosu gerçek PostgreSQL'de: dayanak bildirimler dizi kolonu olarak gidip gelir, profilin anı kaydedilir,
/// kişi başına tek açık askı (ikincisi <c>suspension.already_active</c>), kaldırılmış kayıt yenisine yer açar.
/// </summary>
[Collection(PostgresCollection.Name)]
public class SuspensionPersistenceTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset T0 = TestClock.Now;
    private readonly GraphBuilder _graph = new(fixture);
    private readonly ListLogger<UnitOfWork> _logger = new();

    [Fact]
    public async Task ASuspension_RoundTrips_WithItsReports_AndTheProfileKeepsTheMoment()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (admin, mert, emre) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var report = ReportPolicy.Create(emre, mert, ReportReason.Harassment, "Küfür.", true, false, 0, T0);
        await using (var context = fixture.CreateContext())
        {
            context.Reports.Add(report);
            await context.SaveChangesAsync();
        }

        Guid suspensionId;
        await using (var context = fixture.CreateContext())
        {
            var profile = await context.PlayerProfiles.SingleAsync(p => p.UserId == mert);
            var open = await context.Reports.Where(r => r.ReportedId == mert).ToListAsync();
            var suspension = SuspensionPolicy.Suspend(profile, admin, "Küfür, iki maç.", open, T0);
            context.Suspensions.Add(suspension);
            await context.SaveChangesAsync();
            suspensionId = suspension.Id;
        }

        await using var reader = fixture.CreateContext();
        var saved = await reader.Suspensions.SingleAsync(s => s.Id == suspensionId);
        Assert.Equal((mert, (Guid?)admin, T0, "Küfür, iki maç.", (DateTimeOffset?)null), (saved.UserId, saved.SuspendedById, saved.SuspendedAt, saved.Note, saved.LiftedAt));
        Assert.Equal([report.Id], saved.ReportIds);
        Assert.Equal(T0, (await reader.PlayerProfiles.SingleAsync(p => p.UserId == mert)).SuspendedAt);
        Assert.Equal(T0, (await reader.Reports.SingleAsync(r => r.Id == report.Id)).ReviewedAt);
    }

    [Fact]
    public async Task OneOpenSuspensionPerPlayer_ALiftedOneLeavesRoom()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var (admin, mert) = (await _graph.CreatePlayerAsync(districtId), await _graph.CreatePlayerAsync(districtId));
        var first = SuspensionPolicy.Suspend(new Domain.Entities.PlayerProfile(mert, Position.Forward, districtId), admin, "Bir.", [], T0);
        await using (var context = fixture.CreateContext())
        {
            context.Suspensions.Add(first);
            await context.SaveChangesAsync();
        }

        // Profil kilidini atlayan bir yol (ya da hata) olsa bile veritabanı ikinci açık kaydı almaz.
        var second = SuspensionPolicy.Suspend(new Domain.Entities.PlayerProfile(mert, Position.Forward, districtId), admin, "İki.", [], T0);
        await using (var context = fixture.CreateContext())
        {
            var error = await Assert.ThrowsAsync<DomainException>(() => new UnitOfWork(context, _logger).ExecuteInTransactionAsync(_ =>
            {
                context.Suspensions.Add(second);
                return Task.CompletedTask;
            }, CancellationToken.None));
            Assert.Equal((DomainErrorKind.Conflict, "suspension.already_active"), (error.Kind, error.Code));
        }

        await using (var context = fixture.CreateContext())
        {
            await context.Suspensions.Where(s => s.Id == first.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LiftedAt, T0.AddDays(1)));
            context.Suspensions.Add(second);
            await context.SaveChangesAsync();
        }

        await using var reader = fixture.CreateContext();
        Assert.Equal(2, await reader.Suspensions.CountAsync(s => s.UserId == mert));
    }
}
