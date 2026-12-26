using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Commands.Matches;
using Halisaha.Application.Commands.Squads;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Squads;

/// <summary>
/// Takım maçı (Karar 42-6): "var mısın?" → yönetici seçer → açıklar → boş yer ilana çıkar. Ahmet kaptan, Mert yardımcı, Emre ve Can üye,
/// Selin yabancı. Maç 2'ye 2: dört yer.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SquadMatchEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private readonly SquadScene _s = new(fixture);
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private (Guid Id, string Token) _can;
    private (Guid Id, string Token) _selin;
    private Guid _squad;

    public async Task InitializeAsync()
    {
        await _s.StartAsync();
        _ahmet = await _s.PlayerAsync("Ahmet", "Yılmaz");
        _mert = await _s.PlayerAsync("Mert");
        _emre = await _s.PlayerAsync("Emre");
        _can = await _s.PlayerAsync("Can");
        _selin = await _s.PlayerAsync("Selin");
        _squad = await _s.CreateSquadAsync(_ahmet.Token);
        await _s.JoinAsync(_squad, _ahmet.Token, _mert.Token, _emre.Token, _can.Token);
        await _s.OkAsync("PUT", $"/api/squads/{_squad}/members/{_mert.Id}/deputy", _ahmet.Token, new { enabled = true });
    }

    public async Task DisposeAsync() => await _s.DisposeAsync();

    [Fact]
    public async Task MembersAreAsked_TheManagerChooses_AndTheOpenSpotIsListed()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        Assert.Contains("SquadMatchCall", await _s.Scene.NotificationTypesAsync(_emre.Token));
        Assert.Empty(await _s.SearchAsync(_selin.Token)); // ilanda değil
        Assert.Equal(match, (await _s.GetAsync("/api/me/home", _emre.Token)).GetProperty("questions")[0].GetProperty("matchId").GetGuid());

        await _s.AnswerAsync(match, _mert.Token, coming: false);
        await _s.AnswerAsync(match, _emre.Token, coming: true);
        await _s.AnswerAsync(match, _can.Token, coming: true);
        Assert.Equal(["Ahmet Y."], await _s.RosterAsync(match, _emre.Token)); // "varım" kadroya sokmaz
        Assert.Empty((await _s.GetAsync("/api/me/home", _emre.Token)).GetProperty("questions").EnumerateArray());
        Assert.Equal(2, (await _s.GetAsync("/api/me/home", _ahmet.Token)).GetProperty("rostersToChoose")[0].GetProperty("coming").GetInt32() - 1); // organizatör dahil 3

        // Yardımcı da seçebilir; organizatör listede olmasa da kalır.
        await _s.AnnounceAsync(match, _mert.Token, listOpenSpots: true, _emre.Id);
        Assert.Equal(["Ahmet Y.", "Emre K."], await _s.RosterAsync(match, _emre.Token));
        Assert.Contains("SquadRosterChosen", await _s.Scene.NotificationTypesAsync(_emre.Token));
        Assert.Contains("SquadRosterNotChosen", await _s.Scene.NotificationTypesAsync(_can.Token));

        Assert.Equal(match, Assert.Single(await _s.SearchAsync(_selin.Token)).Id);
        await _s.Scene.JoinAsync(match, _ahmet.Token, _selin.Token);
        var choosing = await _s.GetAsync($"/api/matches/{match}/squad-roster", _ahmet.Token);
        Assert.Equal("Selin K.", choosing.GetProperty("outsiders")[0].GetString());
        Assert.Equal(4, choosing.GetProperty("players").GetArrayLength());
    }

    [Fact]
    public async Task OnlyThoseWhoSaidYesCanBeChosen_AndNoMoreThanFit()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad, type: "WithOpponent"); // iki yer
        await _s.AnswerAsync(match, _mert.Token, coming: true);
        await _s.AnswerAsync(match, _emre.Token, coming: true);
        var url = $"/api/matches/{match}/squad-roster";

        await _s.FailsAsync(HttpStatusCode.Conflict, "match.player_not_coming", "PUT", url, _ahmet.Token, new { playerIds = new[] { _can.Id } });
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.full", "PUT", url, _ahmet.Token, new { playerIds = new[] { _mert.Id, _emre.Id } });
        Assert.Equal(["Ahmet Y."], await _s.RosterAsync(match, _ahmet.Token));
    }

    [Fact]
    public async Task WhoMayDoWhat()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        var url = $"/api/matches/{match}/squad-roster";

        await _s.FailsAsync(HttpStatusCode.Forbidden, "match.not_squad_member", "PUT", $"/api/matches/{match}/answer", _selin.Token, new { coming = true });
        foreach (var token in new[] { _emre.Token, _selin.Token })
        {
            await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "GET", url, token);
            await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "PUT", url, token, new { playerIds = Array.Empty<Guid>() });
            await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_captain", "PUT", $"/api/matches/{match}/organizer", token, new { playerId = _mert.Id });
        }

        await _s.FailsAsync(HttpStatusCode.Conflict, "match.not_listed", "POST", $"/api/matches/{match}/applications", _selin.Token);
        var response = await _s.PostMatchAsync(_emre.Token, _squad);
        await MatchScenario.AssertProblemAsync(response, HttpStatusCode.Forbidden, "squad.not_manager");
        response = await _s.PostMatchAsync(_selin.Token, _squad);
        await MatchScenario.AssertProblemAsync(response, HttpStatusCode.NotFound, "squad.not_found");
    }

    /// <summary>Üye olmayan takımı görür, sayıları ve cevabı görmez; üyenin de "kadroyu seç"i yok.</summary>
    [Fact]
    public async Task TheMatchPage_TellsEachViewerOnlyHisPart()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad, tempo: "Competitive");
        await _s.AnswerAsync(match, _emre.Token, coming: true);

        async Task<string> SquadAsync(string token) => (await _s.GetAsync($"/api/matches/{match}", token)).GetProperty("squad").GetRawText()
            .Replace(_squad.ToString(), "S", StringComparison.Ordinal);

        const string None = "\"opponentMatchId\":null,\"seeksOpponent\":false";
        const string Same = "\"id\":\"S\",\"name\":\"Kartallar\",\"color\":\"Blue\",\"isAnnounced\":false,\"isListed\":false,";
        Assert.Equal($"{{{Same}\"isMember\":false,\"canManage\":false,\"myAnswer\":null,\"coming\":null,\"waiting\":null,{None}}}", await SquadAsync(_selin.Token));
        Assert.StartsWith($"{{{Same}\"isMember\":true,\"canManage\":false,\"myAnswer\":true,\"coming\":2,\"waiting\":2,{None}}}", await SquadAsync(_emre.Token), StringComparison.Ordinal);
        Assert.Contains("\"canManage\":true", await SquadAsync(_mert.Token), StringComparison.Ordinal);
        Assert.Equal("Competitive", (await _s.GetAsync($"/api/matches/{match}", _selin.Token)).GetProperty("tempo").GetString());
    }

    /// <summary>Seçilen kişi maçtan çıkınca cevabı da "yokum" olur; yönetici onu yeniden seçemez.</summary>
    [Fact]
    public async Task LeavingTheMatch_TurnsTheAnswerIntoNo()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        await _s.AnswerAsync(match, _emre.Token, coming: true);
        await _s.AnnounceAsync(match, _ahmet.Token, false, _emre.Id);

        await _s.OkAsync("POST", $"/api/matches/{match}/leave", _emre.Token);

        Assert.Equal(["Ahmet Y."], await _s.RosterAsync(match, _ahmet.Token));
        await _s.FailsAsync(
            HttpStatusCode.Conflict, "match.player_not_coming", "PUT", $"/api/matches/{match}/squad-roster", _ahmet.Token, new { playerIds = new[] { _emre.Id } });
    }

    /// <summary>42-8: takımdan çıkarılan, başlamamış maçlardan da çıkar ve cevabı silinir.</summary>
    [Fact]
    public async Task LeavingTheTeam_LeavesItsUpcomingMatches()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        await _s.AnswerAsync(match, _emre.Token, coming: true);
        await _s.AnnounceAsync(match, _ahmet.Token, false, _emre.Id);

        await _s.OkAsync("DELETE", $"/api/squads/{_squad}/members/{_emre.Id}", _ahmet.Token);

        Assert.Equal(["Ahmet Y."], await _s.RosterAsync(match, _ahmet.Token));
        Assert.False(await _s.Scene.QueryAsync(c => c.SquadAnswers.AnyAsync(a => a.MatchId == match && a.PlayerId == _emre.Id)));
        await _s.FailsAsync(HttpStatusCode.Forbidden, "match.not_squad_member", "PUT", $"/api/matches/{match}/answer", _emre.Token, new { coming = true });
    }

    [Fact]
    public async Task TheMatchIsHandedOverToAManager_NotToAPlainMember()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        var url = $"/api/matches/{match}/organizer";
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.successor_not_manager", "PUT", url, _ahmet.Token, new { playerId = _emre.Id });

        await _s.OkAsync("PUT", url, _ahmet.Token, new { playerId = _mert.Id });

        Assert.Equal("Organizer", (await _s.GetAsync($"/api/matches/{match}", _mert.Token)).GetProperty("viewer").GetProperty("relation").GetString());
        // Eski organizatör yeni kadroda da seçilebilir.
        await _s.AnnounceAsync(match, _mert.Token, false, _ahmet.Id);
        Assert.Equal(["Ahmet Y.", "Mert K."], await _s.RosterAsync(match, _mert.Token));
    }

    [Fact]
    public async Task TwoMatchesOfATeam_AreAtLeastTwoHoursApart_AlsoWhenEdited()
    {
        await _s.CreateMatchAsync(_ahmet.Token, _squad, inHours: 96);
        await MatchScenario.AssertProblemAsync(await _s.PostMatchAsync(_mert.Token, _squad, inHours: 97), HttpStatusCode.Conflict, "squad.match_too_close");
        var later = await _s.CreateMatchAsync(_mert.Token, _squad, inHours: 100);

        var venueId = (await _s.GetAsync($"/api/matches/{later}", _mert.Token)).GetProperty("venue").GetProperty("id").GetInt32();
        await _s.FailsAsync(
            HttpStatusCode.Conflict, "squad.match_too_close", "PUT", $"/api/matches/{later}", _mert.Token,
            new { venueId, startsAt = _s.Scene.Clock.GetUtcNow().AddHours(97) });
        await _s.OkAsync("PUT", $"/api/matches/{later}", _mert.Token, new { venueId, startsAt = _s.Scene.Clock.GetUtcNow().AddHours(101), tempo = "Casual" });
        Assert.Equal("Casual", (await _s.GetAsync($"/api/matches/{later}", _mert.Token)).GetProperty("tempo").GetString());
    }

    /// <summary>"Varım" diyen kadroda olmasa da iptali öğrenir.</summary>
    [Fact]
    public async Task CancellingTellsEveryoneWhoSaidYes()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        await _s.AnswerAsync(match, _emre.Token, coming: true);
        await _s.AnswerAsync(match, _can.Token, coming: false);

        await _s.OkAsync("POST", $"/api/matches/{match}/cancel", _ahmet.Token);

        Assert.Contains("MatchCancelled", await _s.Scene.NotificationTypesAsync(_emre.Token));
        Assert.DoesNotContain("MatchCancelled", await _s.Scene.NotificationTypesAsync(_can.Token));
    }

    [Fact]
    public async Task TheManagersAreRemindedOnce_48HoursBefore()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad, inHours: 96);
        async Task<int> RemindersAsync()
        {
            await _s.RunAsync<SendRosterRemindersHandler>(h => h.HandleAsync(CancellationToken.None));
            return await _s.Scene.QueryAsync(c => c.Notifications.CountAsync(n =>
                n.MatchId == match && n.Type == Domain.Enums.NotificationType.SquadRosterReminder));
        }

        Assert.Equal(0, await RemindersAsync());
        _s.Scene.Clock.Advance(TimeSpan.FromHours(49));
        Assert.Equal(2, await RemindersAsync()); // kaptan ve yardımcı
        Assert.Equal(2, await RemindersAsync());
    }

    /// <summary>Haftalık takım maçı: haftaya bütün takıma yeniden sorulur, eski kadroya haftalık davet gitmez.</summary>
    [Fact]
    public async Task AWeeklyTeamMatch_AsksTheWholeTeamAgain()
    {
        var first = await _s.CreateMatchAsync(_ahmet.Token, _squad, inHours: 24, weekly: true);
        await _s.AnswerAsync(first, _emre.Token, coming: true);
        await _s.AnnounceAsync(first, _ahmet.Token, false, _emre.Id);
        _s.Scene.Clock.Advance(TimeSpan.FromHours(27));
        await _s.RunAsync<OpenWeeklyMatchesHandler>(h => h.HandleAsync(CancellationToken.None));

        var next = await _s.Scene.QueryAsync(c => c.Matches.Where(m => m.PreviousMatchId == first)
            .Select(m => new { m.Id, m.SquadId, m.IsListed, Roster = m.Participations.Count() }).SingleAsync());
        Assert.Equal((_squad, false, 1), (next.SquadId!.Value, next.IsListed, next.Roster));
        Assert.Equal(3, await _s.Scene.QueryAsync(c => c.Notifications.CountAsync(n =>
            n.MatchId == next.Id && n.Type == Domain.Enums.NotificationType.SquadMatchCall)));
        Assert.False(await _s.Scene.QueryAsync(c => c.MatchRequests.AnyAsync(r => r.MatchId == next.Id)));
    }

    /// <summary>Tempo süzgeci: seçilen tempo önce, temposu yazılmamış en sonda, öteki tempo hiç yok. Gün sayısı listeyle aynı.</summary>
    [Fact]
    public async Task TheTempoFilter_PutsUntaggedMatchesLast()
    {
        var untagged = await _s.CreateMatchAsync(_selin.Token, null, inHours: 24);
        var casual = await _s.CreateMatchAsync(_selin.Token, null, tempo: "Casual", inHours: 48);
        await _s.CreateMatchAsync(_selin.Token, null, tempo: "Competitive", inHours: 72);

        Assert.Equal(3, (await _s.SearchAsync(_can.Token)).Count);
        Assert.Equal([(casual, "Casual"), (untagged, null)], await _s.SearchAsync(_can.Token, "Casual"));

        using var json = await MatchScenario.ReadJsonAsync(
            await _s.SendAsync("POST", "/api/matches/search", _can.Token, new { districtId = _s.DistrictId, tempo = "Casual" }));
        Assert.Equal(2, json.RootElement.GetProperty("days").EnumerateArray().Sum(d => d.GetProperty("matches").GetInt32()));
    }

    /// <summary>Aynı anda seçme ve "yokum": hangisi önce gelirse gelsin, "yokum" diyen kadroda kalmaz.</summary>
    [Fact]
    public async Task ChoosingAndDecliningAtTheSameMoment_NeverLeavesADeclinerOnTheRoster()
    {
        for (var round = 0; round < 5; round++)
        {
            var match = await _s.CreateMatchAsync(_ahmet.Token, _squad, inHours: 48 + (round * 3));
            await _s.AnswerAsync(match, _emre.Token, coming: true);

            await Task.WhenAll(
                _s.SendAsync("PUT", $"/api/matches/{match}/squad-roster", _ahmet.Token, new { playerIds = new[] { _emre.Id } }),
                _s.SendAsync("PUT", $"/api/matches/{match}/answer", _emre.Token, new { coming = false }));

            Assert.Equal(["Ahmet Y."], await _s.RosterAsync(match, _ahmet.Token));
        }
    }

    [Fact]
    public async Task AnAnswerWithoutAValue_IsABadRequest_AndAnOrdinaryMatchHasNoAnswer()
    {
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        Assert.Equal(HttpStatusCode.BadRequest, (await _s.SendAsync("PUT", $"/api/matches/{match}/answer", _emre.Token, new { })).StatusCode);

        var ordinary = await _s.CreateMatchAsync(_selin.Token, null, inHours: 30);
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.not_squad_match", "PUT", $"/api/matches/{ordinary}/answer", _emre.Token, new { coming = true });
        Assert.Equal(JsonValueKind.Null, (await _s.GetAsync($"/api/matches/{ordinary}", _emre.Token)).GetProperty("squad").ValueKind);
    }
}
