using System.Net;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Availability;

/// <summary>
/// Davetin denetimi oyuncunun profil kilidi altında (Dilim 28, B2 ve B5). Hikâye: Ahmet perşembe akşamı müsait; Mert'in o akşam iki
/// maçı var.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PoolRaceTests(ApiFixture fixture) : IAsyncLifetime
{
    private const int Thursday = 3; // bugünden 3 gün sonra
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private Task<HttpResponseMessage> InviteAsync(string token, Guid matchId, object body) =>
        _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", token, body);

    private Task<int> InvitationsAsync(Guid playerId) =>
        _scene.QueryAsync(c => c.MatchRequests.CountAsync(r => r.PlayerId == playerId));

    // Doğrudan satır: UserBlock'u yalnızca FriendshipPolicy üretir ve bu testte engeli yazan taraf testin kendisi.
    private Func<Halisaha.Infrastructure.Persistence.HalisahaDbContext, Task> Block(Guid blocker, Guid blocked) => context =>
        context.Database.ExecuteSqlAsync(
            $"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({blocker}, {blocked}, {_scene.Clock.GetUtcNow()})");

    private async Task<((Guid UserId, string Token) Ahmet, (Guid UserId, string Token) Mert, Guid Early, Guid Late)> StoryAsync(int provinceIndex)
    {
        var home = (await _scene.DistrictsAsync(provinceIndex)).Home;
        var ahmet = await _scene.RegisterInAsync("Ahmet", home, "Goalkeeper");
        var mert = await _scene.RegisterInAsync("Mert", home);
        await _scene.SetAvailableAsync(ahmet.Token, [Thursday], ["Evening"], ["Goalkeeper"], [home]);
        return (ahmet, mert,
            await _scene.CreateMatchAtAsync(mert.Token, home, _scene.At(Thursday, 18)),
            await _scene.CreateMatchAtAsync(mert.Token, home, _scene.At(Thursday, 20)));
    }

    [Fact]
    public async Task TwoPoolInvitations_FromTwoMatches_AtTheSameTime_OnlyOneIsSent()
    {
        var (ahmet, mert, early, late) = await StoryAsync(provinceIndex: 60);
        var body = new { playerId = ahmet.UserId, source = "Pool" };

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId, _ => Task.CompletedTask, () => [InviteAsync(mert.Token, early, body), InviteAsync(mert.Token, late, body)]);

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        await MatchScenario.AssertProblemAsync(
            responses.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "invitation.pool_limit");
        Assert.Equal(1, await InvitationsAsync(ahmet.UserId));
    }

    [Fact]
    public async Task ABlock_DuringAPoolInvitation_StopsIt()
    {
        var (ahmet, mert, early, _) = await StoryAsync(provinceIndex: 62);

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId, Block(ahmet.UserId, mert.UserId),
            () => [InviteAsync(mert.Token, early, new { playerId = ahmet.UserId, source = "Pool" })]);

        await MatchScenario.AssertProblemAsync(responses[0], HttpStatusCode.NotFound, "player.not_found");
        Assert.Equal(0, await InvitationsAsync(ahmet.UserId));
    }

    /// <summary>Kilit yalnızca havuzda değil, her davette: arkadaşa giden davet de engelden sonra yazılamaz.</summary>
    [Fact]
    public async Task ABlock_DuringAnInvitationToAFriend_StopsIt()
    {
        var (ahmet, mert, early, _) = await StoryAsync(provinceIndex: 64);
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId, Block(ahmet.UserId, mert.UserId), () => [InviteAsync(mert.Token, early, new { playerId = ahmet.UserId })]);

        await MatchScenario.AssertProblemAsync(responses[0], HttpStatusCode.Conflict, "invitation.unavailable");
        Assert.Equal(0, await InvitationsAsync(ahmet.UserId));
    }

    [Fact]
    public async Task ASuspension_DuringAnInvitationByCode_StopsIt()
    {
        var (ahmet, mert, early, _) = await StoryAsync(provinceIndex: 66);
        var code = await _scene.QueryAsync(c => c.PlayerProfiles.Where(p => p.UserId == ahmet.UserId).Select(p => p.Code).SingleAsync());

        var responses = await _scene.WhileProfileIsLockedAsync(
            ahmet.UserId,
            context => context.PlayerProfiles.Where(p => p.UserId == ahmet.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, _scene.Clock.GetUtcNow())),
            () => [InviteAsync(mert.Token, early, new { playerCode = code })]);

        await MatchScenario.AssertProblemAsync(responses[0], HttpStatusCode.NotFound, "player.not_found");
        Assert.Equal(0, await InvitationsAsync(ahmet.UserId));
    }

    /// <summary>B6: kod zaten daveti açar; "havuzdan geldi" demek yalnızca kaynağın ölçümünü bozardı.</summary>
    [Fact]
    public async Task ACodeWithThePoolSource_Is400()
    {
        var (ahmet, mert, early, _) = await StoryAsync(provinceIndex: 68);
        var code = await _scene.QueryAsync(c => c.PlayerProfiles.Where(p => p.UserId == ahmet.UserId).Select(p => p.Code).SingleAsync());

        using var problem = await MatchScenario.AssertProblemAsync(
            await InviteAsync(mert.Token, early, new { playerCode = code, source = "Pool" }), HttpStatusCode.BadRequest, "validation.failed");

        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("source", out _), problem.RootElement.ToString());
        Assert.Equal(0, await InvitationsAsync(ahmet.UserId));
        Assert.Equal(HttpStatusCode.Created, (await InviteAsync(mert.Token, early, new { playerCode = code })).StatusCode); // kaynaksız serbest
    }
}
