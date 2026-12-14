using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Requests;

/// <summary>Davet önerisi uçtan uca (Dilim 20, karar 20-2 O2): havuz birlikte oynadıklar, kaleci önde, erişim yalnızca organizatör.</summary>
[Collection(ApiCollection.Name)]
public sealed class InviteSuggestionsEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task AfterAPlayedMatch_AhmetSeesTheKeeperFirst_WithoutThePendingOne_AndOnlyTheLineReasons()
    {
        var (ahmet, mert, emre, can) = await PlayOneMatchAsync();
        var next = await _scene.CreateMatchAsync(ahmet.Token);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{next}/applications", can.Token)).StatusCode);

        var response = await _scene.SendAsync("GET", $"/api/matches/{next}/invite-suggestions", ahmet.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        var items = json.RootElement.EnumerateArray().ToList();
        Assert.Equal([emre.UserId, mert.UserId], items.Select(i => i.GetProperty("playerId").GetGuid()));
        Assert.Equal(["GoalkeeperNeeded"], items[0].GetProperty("reasons").EnumerateArray().Select(r => r.GetString()!));
        // Dilim 27: kaleci sinyali hat açığına genişledi; yeni maçta Ahmet tek forvet, karma 7'ye 7'nin iki forvet yeri var.
        Assert.Equal(["ForwardNeeded"], items[1].GetProperty("reasons").EnumerateArray().Select(r => r.GetString()!));
        // Biçim: birlikte oynadıklarım satırı + gerekçe; seviye, ilçe, puan yok.
        Assert.Equal(
            ["displayName", "lastPlayedAt", "matchesTogether", "playerId", "position", "reasons"],
            items[0].EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Emre T.", items[0].GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task OnlyTheOrganizer_OfAnOpenMatch_MayAsk()
    {
        var (ahmet, mert, _, _) = await PlayOneMatchAsync();
        var next = await _scene.CreateMatchAsync(ahmet.Token);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/matches/{next}/invite-suggestions", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/matches/{next}/invite-suggestions", mert.Token), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/matches/{Guid.NewGuid()}/invite-suggestions", ahmet.Token), HttpStatusCode.NotFound, "match.not_found");

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{next}/cancel", ahmet.Token)).StatusCode);
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/matches/{next}/invite-suggestions", ahmet.Token), HttpStatusCode.Conflict, "match.not_open");
    }

    [Fact]
    public async Task ASuggestedPlayer_CanBeInvitedById_AndThenLeavesTheList()
    {
        var (ahmet, mert, emre, _) = await PlayOneMatchAsync();
        var next = await _scene.CreateMatchAsync(ahmet.Token);

        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{next}/invitations", ahmet.Token, new { playerId = emre.UserId })).StatusCode);

        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{next}/invite-suggestions", ahmet.Token));
        Assert.DoesNotContain(json.RootElement.EnumerateArray(), i => i.GetProperty("playerId").GetGuid() == emre.UserId);
        Assert.Contains(json.RootElement.EnumerateArray(), i => i.GetProperty("playerId").GetGuid() == mert.UserId);
    }

    /// <summary>Ahmet (organizatör), Mert (forvet), Emre (kaleci), Can (forvet) bir maç oynar; hepsi "geldi".</summary>
    private async Task<((Guid UserId, string Token) Ahmet, (Guid UserId, string Token) Mert, (Guid UserId, string Token) Emre, (Guid UserId, string Token) Can)>
        PlayOneMatchAsync()
    {
        var ahmet = await RegisterAsync("Ahmet", "Forward");
        var mert = await RegisterAsync("Mert", "Forward");
        var emre = await RegisterAsync("Emre", "Goalkeeper");
        var can = await RegisterAsync("Can", "Forward");
        var played = await _scene.CreateMatchAsync(ahmet.Token);
        foreach (var player in new[] { mert, emre, can })
        {
            await _scene.JoinAsync(played, ahmet.Token, player.Token);
        }

        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{played}/complete", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", $"/api/matches/{played}/attendance", ahmet.Token, new
        {
            entries = new[] { mert, emre, can }.Select(p => new { playerId = p.UserId, attendance = "Present" }).ToArray(),
        })).StatusCode);

        return (ahmet, mert, emre, can);
    }

    private async Task<(Guid UserId, string Token)> RegisterAsync(string firstName, string position)
    {
        var response = await _scene.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName,
            lastName = "Test",
            preferredPosition = position,
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }
}
