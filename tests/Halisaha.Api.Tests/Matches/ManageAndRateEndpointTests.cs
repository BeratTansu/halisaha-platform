using System.Net;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// Dilim 14 uçtan uca: maç sayfasındaki "Yönet" (organizatör) ve "Puan ver" (gelen oyuncu) girişleri bir maçın ömrü boyunca,
/// ve Maçlarım'da organizatörün bekleyen başvuru sayısı. Düğmeler domain'de (ViewerActions + PostMatchWindows) komutlara bağlı;
/// burada SQL'in doğru gerçekleri (yoklama, tamamlanma anı) verdiği sınanır.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ManageAndRateEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        _mert = await _scene.RegisterAsync("Mert", "Kaya");
        _emre = await _scene.RegisterAsync("Emre", "Koç");
        _matchId = await _scene.CreateMatchAsync(_ahmet.Token);
        await _scene.JoinAsync(_matchId, _ahmet.Token, _mert.Token);
        await _scene.JoinAsync(_matchId, _ahmet.Token, _emre.Token);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task AcrossTheMatchsLife_ManageAndRateAppear_AndDisappear_WithTheirCommands()
    {
        Assert.Equal("Manage", await ActionsAsync(_ahmet.Token)); // başlamadan: başvurular, davet, kapasite, iptal
        Assert.Equal("Leave", await ActionsAsync(_mert.Token));

        await MoveClockAsync(TimeSpan.FromMinutes(70));
        Assert.Equal("Manage", await ActionsAsync(_ahmet.Token)); // başladı: tamamlama
        Assert.Equal("", await ActionsAsync(_mert.Token));

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/complete", _ahmet.Token)).StatusCode);
        // Ahmet tamamlayınca "geldi" sayılır; ama puanlayacak başka gelen yok, düğme yine de çıkar (kime: puan sayfasının işi).
        Assert.Equal("Manage,Rate", await ActionsAsync(_ahmet.Token));
        Assert.Equal("", await ActionsAsync(_mert.Token)); // yoklama girilmedi: Mert henüz puan veremez (Karar 5A)

        await MarkAsync(_mert.Id, "Present");
        await MarkAsync(_emre.Id, "Absent");
        Assert.Equal("Rate", await ActionsAsync(_mert.Token));
        Assert.Equal("", await ActionsAsync(_emre.Token)); // gelmedi: puan veremez

        _scene.Clock.Advance(TimeSpan.FromHours(48) + TimeSpan.FromSeconds(1)); // yoklama penceresi kapandı
        Assert.Equal("Manage,Rate", await ActionsAsync(_ahmet.Token)); // Dilim 30: skor ve onay hâlâ Yönet'te

        _scene.Clock.Advance(TimeSpan.FromDays(5)); // puan penceresi (7 gün) kapandı
        Assert.Equal("Manage", await ActionsAsync(_ahmet.Token));
        Assert.Equal("", await ActionsAsync(_mert.Token));

        _scene.Clock.Advance(TimeSpan.FromDays(7)); // onay penceresi (14 gün) de kapandı
        Assert.Equal("", await ActionsAsync(_ahmet.Token));
    }

    [Fact]
    public async Task ACancelledMatch_OffersNothing()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/cancel", _ahmet.Token)).StatusCode);

        Assert.Equal("", await ActionsAsync(_ahmet.Token));
    }

    [Fact]
    public async Task MyMatches_CountsTheApplicationsWaitingForTheOrganizer_Only()
    {
        var can = await _scene.RegisterAsync("Can", "Demir");
        var deniz = await _scene.RegisterAsync("Deniz", "Ak");
        var selin = await _scene.RegisterAsync("Selin", "Er");
        foreach (var player in new[] { can, deniz, selin })
        {
            Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/applications", player.Token)).StatusCode);
        }

        // Selin geri çeker, Deniz reddedilir: yalnızca Can bekler. Ali'ye gönderilen davet sayılmaz (hamle davetlide).
        await RespondAsync(selin.Token, "withdraw", "applicationId", null);
        await RespondAsync(_ahmet.Token, "reject", "id", "Deniz A.");
        var ali = await _scene.RegisterAsync("Ali", "Tan");
        using (var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", ali.Token)))
        {
            var code = me.RootElement.GetProperty("profile").GetProperty("playerCode").GetString();
            Assert.Equal(HttpStatusCode.Created,
                (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/invitations", _ahmet.Token, new { playerCode = code })).StatusCode);
        }

        Assert.Equal(1, await PendingAsync(_ahmet.Token));
        Assert.Equal(0, await PendingAsync(_mert.Token)); // Mert oyuncu: kendi kadrosundaki maçın başvurularını görmez

        await MoveClockAsync(TimeSpan.FromMinutes(1)); // başladı: artık kimse cevap veremez
        Assert.Equal(0, await PendingPastAsync(_ahmet.Token));
    }

    private async Task<string> ActionsAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", token));
        return string.Join(",", json.RootElement.GetProperty("viewer").GetProperty("actions").EnumerateArray().Select(a => a.GetString()));
    }

    private async Task MarkAsync(Guid playerId, string attendance)
    {
        var response = await _scene.SendAsync("PUT", $"/api/matches/{_matchId}/attendance", _ahmet.Token,
            new { entries = new[] { new { playerId, attendance } } });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task RespondAsync(string token, string verb, string idField, string? displayName)
    {
        using var list = await MatchScenario.ReadJsonAsync(await _scene.SendAsync(
            "GET", verb == "withdraw" ? "/api/me/applications" : $"/api/matches/{_matchId}/requests", token));
        var requestId = list.RootElement.EnumerateArray()
            .First(r => displayName is null || r.GetProperty("player").GetProperty("displayName").GetString() == displayName)
            .GetProperty(idField).GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/requests/{requestId}/{verb}", token)).StatusCode);
    }

    private async Task<int> PendingAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/matches", token));
        return json.RootElement.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("match").GetProperty("id").GetGuid() == _matchId).GetProperty("pendingApplications").GetInt32();
    }

    private async Task<int> PendingPastAsync(string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/matches?when=past", token));
        return json.RootElement.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("match").GetProperty("id").GetGuid() == _matchId).GetProperty("pendingApplications").GetInt32();
    }

    private async Task MoveClockAsync(TimeSpan afterStart)
    {
        using var match = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", _ahmet.Token));
        var startsAt = match.RootElement.GetProperty("startsAt").GetDateTimeOffset();
        _scene.Clock.Advance(startsAt + afterStart - _scene.Clock.GetUtcNow());
    }
}
