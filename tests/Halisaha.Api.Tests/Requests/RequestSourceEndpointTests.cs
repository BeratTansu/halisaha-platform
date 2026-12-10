using System.Net;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Requests;

/// <summary>Başvurunun ve davetin kaynağı (Dilim 20, karar 20-7): saklanır, bilinmeyen değer 400, verilmezse boş.</summary>
[Collection(ApiCollection.Name)]
public sealed class RequestSourceEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Theory]
    [InlineData("?source=Suggestion", RequestSource.Suggestion)]
    [InlineData("?source=search", RequestSource.Search)]   // sorgu dizesinde büyük/küçük harf fark etmez
    [InlineData("", null)]
    public async Task AnApplication_KeepsWhereItCameFrom(string query, RequestSource? expected)
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);

        var response = await _scene.SendAsync("POST", $"/api/matches/{matchId}/applications{query}", mert.Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(expected, await SourceOfAsync(matchId, mert.UserId));
    }

    [Theory]
    [InlineData("?source=7")]          // tanımsız sayı: MVC bağlamaz
    [InlineData("?source=whatsapp")]   // tanımadığı ad
    public async Task AnUnknownSource_Is400_AndNothingIsWritten(string query)
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{matchId}/applications{query}", mert.Token), HttpStatusCode.BadRequest, "validation.failed");

        Assert.False(await _scene.QueryAsync(c => c.MatchRequests.AnyAsync(r => r.MatchId == matchId)));
    }

    [Fact]
    public async Task AnInvitation_KeepsItsSource_AndRejectsANumber()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var played = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(played, ahmet.Token, mert.Token);
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{played}/complete", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", $"/api/matches/{played}/attendance", ahmet.Token, new
        {
            entries = new[] { new { playerId = mert.UserId, attendance = "Present" } },
        })).StatusCode);
        var next = await _scene.CreateMatchAsync(ahmet.Token);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{next}/invitations", ahmet.Token, new { playerId = mert.UserId, source = 2 }),
            HttpStatusCode.BadRequest, "validation.failed");
        var invited = await _scene.SendAsync("POST", $"/api/matches/{next}/invitations", ahmet.Token, new { playerId = mert.UserId, source = "Suggestion" });

        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        Assert.Equal(RequestSource.Suggestion, await SourceOfAsync(next, mert.UserId));
    }

    private Task<RequestSource?> SourceOfAsync(Guid matchId, Guid playerId) =>
        _scene.QueryAsync(c => c.MatchRequests.Where(r => r.MatchId == matchId && r.PlayerId == playerId).Select(r => r.Source).SingleAsync());
}
