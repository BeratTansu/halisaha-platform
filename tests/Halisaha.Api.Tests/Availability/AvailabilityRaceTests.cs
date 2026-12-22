using System.Net;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Availability;

/// <summary>Müsaitliği yazan iki istek, ya da yazan bir istekle hesabın silinmesi, aynı anda (Dilim 28, B3 ve B4).</summary>
[Collection(ApiCollection.Name)]
public sealed class AvailabilityRaceTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Extend = "/api/me/availability/extend";
    private MatchScenario _scene = null!;
    private int _home;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _home = (await _scene.DistrictsAsync(provinceIndex: 30)).Home;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private Task<HttpResponseMessage> PutAsync(string token, bool repeats = false) =>
        _scene.PutAvailabilityAsync(token, [1], ["Evening"], ["Any"], [_home], repeats: repeats);

    private Task<int> RowsAsync(Guid userId) => _scene.QueryAsync(c => c.PlayerAvailabilities.CountAsync(a => a.UserId == userId));

    /// <summary>Hesap silmenin profil kilidi altında yaptığı: profil silinmiş, müsaitlik satırı yok.</summary>
    private Func<Halisaha.Infrastructure.Persistence.HalisahaDbContext, Task> DeleteAccount(Guid userId) => async context =>
    {
        await context.PlayerProfiles.Where(p => p.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedAt, _scene.Clock.GetUtcNow()));
        await context.PlayerAvailabilities.Where(a => a.UserId == userId).ExecuteDeleteAsync();
    };

    [Fact]
    public async Task ASave_DuringAccountDeletion_LeavesNoRowBehind()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _home);

        var responses = await _scene.WhileProfileIsLockedAsync(ahmet.UserId, DeleteAccount(ahmet.UserId), () => [PutAsync(ahmet.Token)]);

        Assert.Equal(0, await RowsAsync(ahmet.UserId)); // KVKK: silinen hesabın zamanı ve ilçesi kalmaz
        await MatchScenario.AssertProblemAsync(responses[0], HttpStatusCode.Conflict, "availability.profile_required");
    }

    [Fact]
    public async Task AnExtend_DuringASuspension_IsRefused()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _home);
        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Evening"], ["Any"], [_home], repeats: true);
        var before = await _scene.QueryAsync(c => c.PlayerAvailabilities.Where(a => a.UserId == ahmet.UserId).Select(a => a.ExpiresAt).SingleAsync());
        _scene.Clock.Advance(TimeSpan.FromDays(1));

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId,
            context => context.PlayerProfiles.Where(p => p.UserId == ahmet.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, _scene.Clock.GetUtcNow())),
            () => [_scene.SendAsync("POST", Extend, ahmet.Token)]);

        await MatchScenario.AssertProblemAsync(responses[0], HttpStatusCode.Conflict, "availability.profile_required");
        Assert.Equal(before, await _scene.QueryAsync(c => c.PlayerAvailabilities.Where(a => a.UserId == ahmet.UserId).Select(a => a.ExpiresAt).SingleAsync()));
    }

    /// <summary>
    /// Ahmet bir sekmede haftalık müsaitliğini "yalnızca yarın" yapar, öbür sekmede "Uzat"a basar. Uzatma eski (haftalık) satırı
    /// okuyup yazarsa tek seferlik müsaitlik 28 gün yaşar.
    /// </summary>
    [Fact]
    public async Task AnExtend_DuringASwitchToOneOff_DoesNotStretchTheOneOff()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _home);
        await _scene.SetAvailableAsync(ahmet.Token, [1], ["Evening"], ["Any"], [_home], repeats: true);
        _scene.Clock.Advance(TimeSpan.FromHours(1)); // saat dururken uzatma aynı bitişi yazar, kusur görünmezdi
        var end = AvailabilityWindow.EndOf(_scene.Today().AddDays(1), Halisaha.Domain.Enums.AvailabilitySlots.Evening, AvailabilitySteps.Turkey);

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId,
            context => context.PlayerAvailabilities.Where(a => a.UserId == ahmet.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Repeats, false).SetProperty(a => a.ExpiresAt, end)),
            () => [_scene.SendAsync("POST", Extend, ahmet.Token)]);

        var row = await _scene.QueryAsync(c => c.PlayerAvailabilities.AsNoTracking().SingleAsync(a => a.UserId == ahmet.UserId));
        Assert.Equal((false, end), (row.Repeats, row.ExpiresAt));
        await MatchScenario.AssertProblemAsync(responses[0], HttpStatusCode.Conflict, "availability.not_repeating");
    }

    [Fact]
    public async Task TwoFirstSaves_AtTheSameTime_BothSucceed_WithOneRow()
    {
        var ahmet = await _scene.RegisterInAsync("Ahmet", _home);

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId, _ => Task.CompletedTask, () => [PutAsync(ahmet.Token), PutAsync(ahmet.Token, repeats: true)]);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        Assert.Equal(1, await RowsAsync(ahmet.UserId));
    }
}
