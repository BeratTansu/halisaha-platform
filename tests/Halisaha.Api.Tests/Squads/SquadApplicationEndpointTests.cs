using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Commands.Squads;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Squads;

/// <summary>
/// Karar 42, Paket 3: "topçu arıyoruz" ilanı, başvuru ve maçtan sonra takıma girme. Yurt Spor: Ahmet kaptan, Mert yardımcı, Emre üye.
/// Volkan ve Selin takımda değil.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SquadApplicationEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private readonly SquadScene _s = new(fixture);
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private (Guid Id, string Token) _volkan;
    private (Guid Id, string Token) _selin;
    private Guid _yurt;

    private string Ad => $"/api/squads/{_yurt}/player-ad";

    private string Applications => $"/api/squads/{_yurt}/applications";

    public async Task InitializeAsync()
    {
        await _s.StartAsync();
        _ahmet = await _s.PlayerAsync("Ahmet", "Yılmaz");
        _mert = await _s.PlayerAsync("Mert");
        _emre = await _s.PlayerAsync("Emre");
        _volkan = await _s.PlayerAsync("Volkan", "Rüzgar");
        _selin = await _s.PlayerAsync("Selin");
        _yurt = await _s.CreateSquadAsync(_ahmet.Token, "Yurt Spor");
        await _s.JoinAsync(_yurt, _ahmet.Token, _mert.Token, _emre.Token);
        await _s.OkAsync("PUT", $"/api/squads/{_yurt}/members/{_mert.Id}/deputy", _ahmet.Token, new { enabled = true });
    }

    public async Task DisposeAsync() => await _s.DisposeAsync();

    private Task OpenAsync(params string[] positions) => _s.OkAsync("PUT", Ad, _mert.Token, new { positions });

    /// <summary>Liste bütün ili getirir, veritabanı ortak: yalnızca bu testin takımı.</summary>
    private async Task<JsonElement?> CardAsync(string viewer) =>
        (await _s.GetAsync($"/api/squads/seeking?districtId={_s.DistrictId}", viewer)).EnumerateArray()
            .Where(r => r.GetProperty("squad").GetProperty("id").GetGuid() == _yurt).Cast<JsonElement?>().SingleOrDefault();

    private async Task<Guid?> PostAsync(string url, string token, object? body = null)
    {
        var response = await _s.SendAsync("POST", url, token, body);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        using var json = await MatchScenario.ReadJsonAsync(response);
        var id = json.RootElement.GetProperty("id");
        Assert.Equal(id.ValueKind == JsonValueKind.Null, json.RootElement.GetProperty("joined").GetBoolean());
        return id.ValueKind == JsonValueKind.Null ? null : id.GetGuid();
    }

    private Task<int> MembersAsync() => _s.Scene.QueryAsync(c => c.Squads.Where(s => s.Id == _yurt).SelectMany(s => s.Members).CountAsync());

    /// <summary>Volkan ilandan gelip takımın maçında oynar ve "geldi" işaretlenir.</summary>
    private async Task VolkanPlaysAsync(string attendance = "Present")
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _yurt);
        await _s.AnnounceAsync(match, _ahmet.Token, listOpenSpots: true);
        await _s.Scene.JoinAsync(match, _ahmet.Token, _volkan.Token);
        _s.Scene.Clock.Advance(TimeSpan.FromHours(98));
        await _s.OkAsync("POST", $"/api/matches/{match}/complete", _ahmet.Token);
        await _s.OkAsync("PUT", $"/api/matches/{match}/attendance", _ahmet.Token,
            new { entries = new[] { new { playerId = _volkan.Id, attendance } } });
    }

    [Fact]
    public async Task TheAd_IsOffByDefault_AndShowsNoMemberList()
    {
        Assert.Null(await CardAsync(_selin.Token));
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.not_seeking_players", "POST", Applications, _selin.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "PUT", Ad, _emre.Token, new { positions = new[] { "Goalkeeper" } });
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", "PUT", Ad, _selin.Token, new { positions = new[] { "Goalkeeper" } });
        await _s.FailsAsync(HttpStatusCode.BadRequest, "squad.invalid_positions", "PUT", Ad, _mert.Token, new { positions = Array.Empty<string>() });

        await OpenAsync("Goalkeeper", "Forward");
        var card = (await CardAsync(_selin.Token))!.Value;
        Assert.Equal(
            ["applicationId", "canApply", "captainName", "districtName", "isMine", "memberCount", "playedRecently", "positions", "squad", "tempo"],
            card.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("Ahmet Y.", 3, true, false), (card.GetProperty("captainName").GetString(), card.GetProperty("memberCount").GetInt32(),
            card.GetProperty("canApply").GetBoolean(), card.GetProperty("isMine").GetBoolean()));
        Assert.Equal(["Goalkeeper", "Forward"], card.GetProperty("positions").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal((true, false), ((await CardAsync(_emre.Token))!.Value is var mine ? (mine.GetProperty("isMine").GetBoolean(), mine.GetProperty("canApply").GetBoolean()) : default));

        await _s.OkAsync("DELETE", Ad, _ahmet.Token);
        Assert.Null(await CardAsync(_selin.Token));
        await OpenAsync("Any");
        _s.Scene.Clock.Advance(TimeSpan.FromDays(30));
        Assert.Null(await CardAsync(_selin.Token));
    }

    [Fact]
    public async Task ApplyThenTakenIn()
    {
        await OpenAsync("Any");
        var id = await PostAsync(Applications, _volkan.Token);
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.application_pending", "POST", Applications, _volkan.Token);
        Assert.Equal(id, (await CardAsync(_volkan.Token))!.Value.GetProperty("applicationId").GetGuid());
        Assert.Contains("SquadApplicationReceived", await _s.Scene.NotificationTypesAsync(_mert.Token));
        Assert.Equal(1, (await _s.GetAsync("/api/me/home", _mert.Token)).GetProperty("applications")[0].GetProperty("count").GetInt32());
        Assert.Empty((await _s.GetAsync("/api/me/home", _emre.Token)).GetProperty("applications").EnumerateArray());

        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "GET", Applications, _emre.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", "GET", Applications, _volkan.Token);
        var row = (await _s.GetAsync(Applications, _mert.Token)).GetProperty("applications")[0];
        Assert.Equal(("Volkan R.", 3, false),
            (row.GetProperty("displayName").GetString(), row.GetProperty("level").GetInt32(), row.GetProperty("playedWithUs").GetBoolean()));

        // Profilini gizleyenin seviyesi kaptana da çıkmaz.
        await _s.Scene.QueryAsync(c => c.Database.ExecuteSqlAsync($"UPDATE \"PlayerProfiles\" SET \"ShowProfileToFriends\" = false WHERE \"UserId\" = {_volkan.Id}"));
        Assert.Equal(JsonValueKind.Null, (await _s.GetAsync(Applications, _mert.Token)).GetProperty("applications")[0].GetProperty("level").ValueKind);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "POST", $"{Applications}/{id}/accept", _emre.Token);

        await _s.OkAsync("POST", $"{Applications}/{id}/accept", _mert.Token);
        Assert.Equal(4, await MembersAsync());
        Assert.Contains("SquadApplicationAccepted", await _s.Scene.NotificationTypesAsync(_volkan.Token));
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.application_not_found", "POST", $"{Applications}/{id}/accept", _ahmet.Token);
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.already_member", "POST", Applications, _volkan.Token);
    }

    [Fact]
    public async Task ARejectedPlayer_WaitsAMonth_AndABlockedOneSeesNothing()
    {
        await OpenAsync("Any");
        var id = await PostAsync(Applications, _volkan.Token);
        await _s.OkAsync("POST", $"{Applications}/{id}/reject", _ahmet.Token);
        Assert.False((await CardAsync(_volkan.Token))!.Value.GetProperty("canApply").GetBoolean());
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.application_unavailable", "POST", Applications, _volkan.Token);
        _s.Scene.Clock.Advance(TimeSpan.FromDays(30));
        await OpenAsync("Any");
        Assert.NotNull(await PostAsync(Applications, _volkan.Token));

        // Engel başvurudan sonra gelirse de başvuru yöneticiye görünmez.
        await _s.Scene.QueryAsync(c => c.Database.ExecuteSqlAsync(
            $"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({_volkan.Id}, {_mert.Id}, {_s.Scene.Clock.GetUtcNow()})"));
        Assert.Null(await CardAsync(_volkan.Token));
        Assert.Empty((await _s.GetAsync(Applications, _ahmet.Token)).GetProperty("applications").EnumerateArray());
    }

    [Fact]
    public async Task ThePlayerTakesItBack_AndFiveIsTheLimit()
    {
        await OpenAsync("Any");
        var id = await PostAsync(Applications, _volkan.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.application_not_found", "DELETE", $"/api/me/squad-applications/{id}", _selin.Token);
        await _s.OkAsync("DELETE", $"/api/me/squad-applications/{id}", _volkan.Token);
        Assert.True((await CardAsync(_volkan.Token))!.Value.GetProperty("canApply").GetBoolean());

        var others = new List<Guid>();
        foreach (var captain in new[] { _emre.Token, _emre.Token, _emre.Token, _selin.Token, _selin.Token })
        {
            others.Add(await _s.CreateSquadAsync(captain, $"Takım {others.Count}"));
            await _s.OkAsync("PUT", $"/api/squads/{others[^1]}/player-ad", captain, new { positions = new[] { "Any" } });
        }

        // İkisi aynı anda: sınırı birlikte aşamazlar.
        foreach (var squad in others.Take(4))
        {
            await PostAsync($"/api/squads/{squad}/applications", _volkan.Token);
        }

        var racing = await Task.WhenAll(
            _s.SendAsync("POST", $"/api/squads/{others[4]}/applications", _volkan.Token), _s.SendAsync("POST", Applications, _volkan.Token));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], racing.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task SomeoneWhoJustPlayed_CanApplyWithoutAnAd_OrBeInvited()
    {
        await VolkanPlaysAsync();
        Assert.True((await CardAsync(_volkan.Token))!.Value.GetProperty("playedRecently").GetBoolean());
        var guest = (await _s.GetAsync(Applications, _mert.Token)).GetProperty("guests")[0];
        Assert.Equal(("Volkan R.", false), (guest.GetProperty("displayName").GetString(), guest.GetProperty("isInvited").GetBoolean()));

        // Mert maçta yoktu; yine de takımın yöneticisi olarak davet edebilir. İki taraf da isteyince doğrudan girer.
        Assert.NotNull(await PostAsync($"/api/squads/{_yurt}/invitations", _mert.Token, new { playerId = _volkan.Id }));
        Assert.True((await _s.GetAsync(Applications, _mert.Token)).GetProperty("guests")[0].GetProperty("isInvited").GetBoolean());
        Assert.Null(await PostAsync(Applications, _volkan.Token));
        Assert.Equal(4, await MembersAsync());
        Assert.False(await _s.Scene.QueryAsync(c => c.SquadInvitations.AnyAsync(i => i.SquadId == _yurt)));
    }

    [Fact]
    public async Task AnInvitationToAnApplicant_TakesHimInAtOnce_ButOnlyForTwoWeeksAfterTheMatch()
    {
        await VolkanPlaysAsync();
        await PostAsync(Applications, _volkan.Token);
        Assert.True((await _s.GetAsync(Applications, _ahmet.Token)).GetProperty("applications")[0].GetProperty("playedWithUs").GetBoolean());
        Assert.Null(await PostAsync($"/api/squads/{_yurt}/invitations", _mert.Token, new { playerId = _volkan.Id }));
        Assert.Equal(4, await MembersAsync());

        await _s.OkAsync("POST", $"/api/squads/{_yurt}/leave", _volkan.Token);
        _s.Scene.Clock.Advance(TimeSpan.FromDays(14));
        Assert.Null(await CardAsync(_volkan.Token));
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.not_seeking_players", "POST", Applications, _volkan.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "invitation.not_teammate", "POST", $"/api/squads/{_yurt}/invitations", _mert.Token, new { playerId = _volkan.Id });
    }

    [Fact]
    public async Task ANoShow_IsNotSomeoneWhoPlayed()
    {
        await VolkanPlaysAsync("Absent");
        Assert.Null(await CardAsync(_volkan.Token));
        Assert.Empty((await _s.GetAsync(Applications, _ahmet.Token)).GetProperty("guests").EnumerateArray());
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.not_seeking_players", "POST", Applications, _volkan.Token);
    }

    [Fact]
    public async Task ApplicationsGo_WhenThePlayerJoinsByLink_OrTheTeamCloses_AndAfterTheirTime()
    {
        await OpenAsync("Any");
        await PostAsync(Applications, _volkan.Token);
        await PostAsync(Applications, _selin.Token);
        await _s.JoinAsync(_yurt, _ahmet.Token, _volkan.Token);
        Assert.Equal(1, await _s.Scene.QueryAsync(c => c.SquadApplications.CountAsync(a => a.SquadId == _yurt)));

        _s.Scene.Clock.Advance(TimeSpan.FromDays(14));
        await _s.RunAsync<CleanUpSquadDataHandler>(h => h.HandleAsync(default));
        Assert.Equal(0, await _s.Scene.QueryAsync(c => c.SquadApplications.CountAsync(a => a.SquadId == _yurt)));

        await PostAsync(Applications, _selin.Token);
        await _s.OkAsync("POST", $"/api/squads/{_yurt}/close", _ahmet.Token);
        Assert.Equal(0, await _s.Scene.QueryAsync(c => c.SquadApplications.CountAsync(a => a.SquadId == _yurt)));
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", "POST", Applications, _volkan.Token);
    }
}
