using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Commands.Mvp;
using Halisaha.Application.Commands.Opponents;
using Halisaha.Application.Commands.Squads;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Squads;

/// <summary>
/// Rakip bulma (Karar 42, Paket 2), hepsi gerçek uçlardan ve gerçek veritabanıyla. Yurt Spor: Ahmet kaptan, Mert yardımcı, Emre. Bucak
/// United: Kaan kaptan, Emre (iki takımda). Selin yabancı.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class OpponentEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private readonly SquadScene _s = new(fixture);
    private (Guid Id, string Token) _ahmet, _mert, _emre, _kaan, _selin;
    private Guid _yurt, _bucak;

    public async Task InitializeAsync()
    {
        await _s.StartAsync();
        _ahmet = await _s.PlayerAsync("Ahmet", "Yılmaz");
        _mert = await _s.PlayerAsync("Mert");
        _emre = await _s.PlayerAsync("Emre");
        _kaan = await _s.PlayerAsync("Kaan");
        _selin = await _s.PlayerAsync("Selin");
        _yurt = await _s.CreateSquadAsync(_ahmet.Token, "Yurt Spor");
        await _s.JoinAsync(_yurt, _ahmet.Token, _mert.Token, _emre.Token);
        await _s.OkAsync("PUT", $"/api/squads/{_yurt}/members/{_mert.Id}/deputy", _ahmet.Token, new { enabled = true });
        _bucak = await _s.CreateSquadAsync(_kaan.Token, "Bucak United");
        await _s.JoinAsync(_bucak, _kaan.Token, _emre.Token);
    }

    public async Task DisposeAsync() => await _s.DisposeAsync();

    private DateTimeOffset At(double hours) => _s.Scene.Clock.GetUtcNow().AddHours(hours);

    private object Terms(double inHours = 96) => new { venueId = _s.VenueId, startsAt = At(inHours), teamSize = 2, pricePerPlayer = 200, tempo = "Balanced" };

    private async Task<Guid> PostIdAsync(string url, string token, object body)
    {
        var response = await _s.SendAsync("POST", url, token, body);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private Task<Guid> PostAdAsync(Guid squad, string token, int days = 4) => PostIdAsync(
        $"/api/squads/{squad}/ads", token, new { day = DateOnly.FromDateTime(At(days * 24).DateTime), slot = "Evening", teamSize = 7, tempo = "Casual" });

    private Task<Guid> OfferToAdAsync(Guid adId, double inHours = 96) => PostIdAsync(
        $"/api/squads/{_yurt}/offers", _mert.Token,
        new { adId, venueId = _s.VenueId, startsAt = At(inHours), teamSize = 2, pricePerPlayer = 200, tempo = "Balanced" });

    private async Task<Guid> AcceptAsync(Guid offerId, string token)
    {
        var response = await _s.SendAsync("POST", $"/api/squad-offers/{offerId}/accept", token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("matchId").GetGuid();
    }

    private Task<JsonElement> PairingAsync(Guid match, string viewer) => _s.GetAsync($"/api/matches/{match}/opponent", viewer);

    /// <summary>Bucak ilan verir, Yurt teklif eder, Kaan kabul eder. Yurt'un maçını Mert yürütür (teklifi o gönderdi).</summary>
    private async Task<(Guid Yurt, Guid Bucak)> PairAsync()
    {
        var bucak = await AcceptAsync(await OfferToAdAsync(await PostAdAsync(_bucak, _kaan.Token)), _kaan.Token);
        return ((await PairingAsync(bucak, _kaan.Token)).GetProperty("opponentMatchId").GetGuid(), bucak);
    }

    /// <summary>Liste bütün ili getirir, veritabanı ortak: yalnızca bu testin takımları.</summary>
    private async Task<List<JsonElement>> SearchAsync(string viewer) =>
        [.. (await _s.GetAsync($"/api/opponents?districtId={_s.DistrictId}", viewer)).EnumerateArray()
            .Where(r => r.GetProperty("squad").GetProperty("id").GetGuid() is var id && (id == _yurt || id == _bucak))];

    [Fact]
    public async Task AnAd_AnOffer_AndTwoLinkedMatches()
    {
        var ad = await PostAdAsync(_bucak, _kaan.Token);
        var row = Assert.Single(await SearchAsync(_selin.Token));
        Assert.Equal((ad, "Evening", 7, false), (row.GetProperty("adId").GetGuid(), row.GetProperty("slot").GetString(), row.GetProperty("teamSize").GetInt32(), row.GetProperty("isMine").GetBoolean()));
        Assert.True(Assert.Single(await SearchAsync(_kaan.Token)).GetProperty("isMine").GetBoolean());

        var target = await _s.GetAsync($"/api/squads/{_yurt}/offer-target?adId={ad}", _mert.Token);
        Assert.Equal(("Bucak United", 1), (target.GetProperty("squad").GetProperty("name").GetString(), target.GetProperty("commonPlayers").GetInt32())); // Emre

        var offer = await OfferToAdAsync(ad);
        Assert.Contains("SquadOfferReceived", await _s.Scene.NotificationTypesAsync(_kaan.Token));
        Assert.Equal(1, (await _s.GetAsync("/api/me/home", _kaan.Token)).GetProperty("offers")[0].GetProperty("count").GetInt32());
        var incoming = (await _s.GetAsync($"/api/squads/{_bucak}/opponents", _kaan.Token)).GetProperty("incoming")[0];
        Assert.Equal((offer, "Yurt Spor", true), (incoming.GetProperty("id").GetGuid(), incoming.GetProperty("other").GetProperty("name").GetString(), incoming.GetProperty("canCounter").GetBoolean()));

        var bucak = await AcceptAsync(offer, _kaan.Token);
        var pairing = await PairingAsync(bucak, _kaan.Token);
        var yurt = pairing.GetProperty("opponentMatchId").GetGuid();
        Assert.Equal(("Yurt Spor", "Mert K.", false, false), (pairing.GetProperty("them").GetProperty("name").GetString(),
            pairing.GetProperty("organizerName").GetString(), pairing.GetProperty("weBook").GetBoolean(), pairing.GetProperty("venueIsBooked").GetBoolean()));
        Assert.True((await PairingAsync(yurt, _mert.Token)).GetProperty("weBook").GetBoolean()); // sahayı teklifi gönderen tutar
        Assert.Empty(await SearchAsync(_selin.Token)); // ilan kapandı

        // İki takımın da üyelerine soruldu; gönderenler haber aldı.
        Assert.Equal(2, (await _s.GetAsync("/api/me/home", _emre.Token)).GetProperty("questions").GetArrayLength());
        Assert.Contains("OpponentFound", await _s.Scene.NotificationTypesAsync(_ahmet.Token));
        Assert.Equal(yurt, (await _s.GetAsync($"/api/matches/{bucak}", _selin.Token)).GetProperty("squad").GetProperty("opponentMatchId").GetGuid());
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad_offer.not_open", "POST", $"/api/squad-offers/{offer}/accept", _kaan.Token);
    }

    [Fact]
    public async Task OffersBelongToTheTwoTeamsManagers()
    {
        var ad = await PostAdAsync(_bucak, _kaan.Token);
        var offer = await OfferToAdAsync(ad);
        var body = new { adId = ad, venueId = _s.VenueId, startsAt = At(96), teamSize = 2 };

        foreach (var (method, url) in new[]
                 {
                     ("GET", $"/api/opponents?districtId={_s.DistrictId}"), ("GET", $"/api/squads/{_yurt}/opponents"), ("POST", $"/api/squads/{_yurt}/ads"),
                     ("POST", $"/api/squads/{_yurt}/offers"), ("POST", $"/api/squad-offers/{offer}/accept"), ("DELETE", $"/api/squad-offers/{offer}"),
                 })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _s.SendAsync(method, url, null, method == "POST" ? new { } : null)).StatusCode);
        }

        // Yabancıya takım ve teklif yok; sıradan üyeye yetki yok.
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", "GET", $"/api/squads/{_yurt}/opponents", _selin.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", "POST", $"/api/squads/{_yurt}/offers", _selin.Token, body);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad_offer.not_found", "POST", $"/api/squad-offers/{offer}/accept", _selin.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad_offer.not_found", "POST", $"/api/squad-offers/{offer}/reject", _mert.Token); // gönderen taraf
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad_offer.not_found", "DELETE", $"/api/squad-offers/{offer}", _kaan.Token); // alan taraf
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "GET", $"/api/squads/{_yurt}/opponents", _emre.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "POST", $"/api/squad-offers/{offer}/accept", _emre.Token);

        // Id'sini bilmek yetmez: ne ilan, ne bağlantı, ne eski rakip.
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad_offer.not_reachable", "POST", $"/api/squads/{_bucak}/offers", _kaan.Token,
            new { toSquadId = _yurt, venueId = _s.VenueId, startsAt = At(96), teamSize = 2 });
        await _s.FailsAsync(HttpStatusCode.BadRequest, "squad_offer.invalid_target", "POST", $"/api/squads/{_bucak}/offers", _kaan.Token, Terms());
    }

    [Fact]
    public async Task AnOfferLink_OpensTheWay_UntilItIsRenewed()
    {
        var response = await _s.SendAsync("POST", $"/api/squads/{_yurt}/offer-code", _mert.Token);
        using var json = await MatchScenario.ReadJsonAsync(response);
        var code = json.RootElement.GetProperty("code").GetGuid();
        await _s.OkAsync("GET", $"/api/squads/{_bucak}/offer-target?code={code}", _kaan.Token);
        var offer = await PostIdAsync($"/api/squads/{_bucak}/offers", _kaan.Token, new { code, venueId = _s.VenueId, startsAt = At(96), teamSize = 2 });

        // Ters yönde de ikinci teklif yok; karşılık "başka saat"tir ve bekleme başlatmaz.
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad_offer.already_pending", "POST", $"/api/squads/{_bucak}/offers", _kaan.Token,
            new { code, venueId = _s.VenueId, startsAt = At(120), teamSize = 2 });
        var counter = await PostIdAsync($"/api/squad-offers/{offer}/counter", _ahmet.Token, new { venueId = _s.VenueId, startsAt = At(110), teamSize = 2 });
        await _s.OkAsync("DELETE", $"/api/squad-offers/{counter}", _mert.Token);

        await _s.OkAsync("DELETE", $"/api/squads/{_yurt}/offer-code", _ahmet.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad_offer.link_invalid", "GET", $"/api/squads/{_bucak}/offer-target?code={code}", _kaan.Token);
    }

    [Fact]
    public async Task AReadyMatch_IsJoinedAsItIs_AndOneOfTwoRacingAcceptsWins()
    {
        var third = await _s.CreateSquadAsync(_selin.Token, "Kampüs Yıldız");
        var ready = await _s.CreateMatchAsync(_kaan.Token, _bucak, type: "WithOpponent");
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "PUT", $"/api/matches/{ready}/seeking-opponent", _emre.Token, new { enabled = true });
        await _s.OkAsync("PUT", $"/api/matches/{ready}/seeking-opponent", _kaan.Token, new { enabled = true });
        Assert.Equal(ready, Assert.Single(await SearchAsync(_selin.Token)).GetProperty("matchId").GetGuid());

        var one = await PostIdAsync($"/api/squads/{_yurt}/offers", _ahmet.Token, new { matchId = ready });
        var two = await PostIdAsync($"/api/squads/{third}/offers", _selin.Token, new { matchId = ready });
        var results = await Task.WhenAll(new[] { one, two }.Select(o => _s.SendAsync("POST", $"/api/squad-offers/{o}/accept", _kaan.Token)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.StatusCode).Order());
        // Takımlarla sayılır, saatle değil: ortak veritabanında başka testin aynı saniyeye denk gelen maçları da var.
        Guid?[] squads = [_yurt, _bucak, third];
        Assert.Equal(2, await _s.Scene.QueryAsync(c => c.Matches.CountAsync(m => m.PairingId != null && squads.Contains(m.SquadId))));
        var pairing = await PairingAsync(ready, _kaan.Token);
        Assert.Equal((true, true), (pairing.GetProperty("weBook").GetBoolean(), pairing.GetProperty("venueIsBooked").GetBoolean()));
        var loser = results[0].StatusCode == HttpStatusCode.OK ? _selin.Token : _ahmet.Token;
        Assert.Contains("SquadOfferClosed", await _s.Scene.NotificationTypesAsync(loser));
    }

    [Fact]
    public async Task AMovedReadyMatch_DoesNotTakeAnOldOffer_AndABusyTeamCannotAccept()
    {
        var ready = await _s.CreateMatchAsync(_kaan.Token, _bucak, type: "WithOpponent");
        await _s.OkAsync("PUT", $"/api/matches/{ready}/seeking-opponent", _kaan.Token, new { enabled = true });
        var offer = await PostIdAsync($"/api/squads/{_yurt}/offers", _ahmet.Token, new { matchId = ready });
        await _s.OkAsync("PUT", $"/api/matches/{ready}", _kaan.Token, new { venueId = _s.VenueId, startsAt = At(100) });
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad_offer.terms_changed", "POST", $"/api/squad-offers/{offer}/accept", _kaan.Token);

        await _s.CreateMatchAsync(_ahmet.Token, _yurt, inHours: 97);
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.match_too_close", "POST", $"/api/squad-offers/{offer}/accept", _kaan.Token);
        // Bucak'ın maçı 100. saatte: kendisine gelen teklifi de 2 saatten yakına kabul edemez.
        await _s.OkAsync("POST", $"/api/squad-offers/{offer}/reject", _kaan.Token);
        var tooClose = await OfferToAdAsync(await PostAdAsync(_bucak, _kaan.Token), inHours: 101.5);
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.match_too_close", "POST", $"/api/squad-offers/{tooClose}/accept", _kaan.Token);
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.cannot_seek_opponent", "POST", "/api/matches", _kaan.Token,
            new { venueId = _s.VenueId, type = "Mixed", startsAt = At(200), teamSize = 2, squadId = _bucak, seekOpponent = true });
    }

    [Fact]
    public async Task APlayerOfBothTeams_ChoosesOneSide()
    {
        var (yurt, bucak) = await PairAsync();
        await _s.AnswerAsync(yurt, _emre.Token, coming: true);
        await _s.AnswerAsync(bucak, _emre.Token, coming: true); // fikrini değiştirdi: ilk "varım" düşer
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.player_not_coming", "PUT", $"/api/matches/{yurt}/squad-roster", _mert.Token,
            new { playerIds = new[] { _emre.Id }, listOpenSpots = false });

        await _s.AnnounceAsync(bucak, _kaan.Token, listOpenSpots: false, _emre.Id);
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.on_other_side", "PUT", $"/api/matches/{yurt}/answer", _emre.Token, new { coming = true });
        await _s.AnswerAsync(bucak, _emre.Token, coming: false);
        await _s.AnswerAsync(yurt, _emre.Token, coming: true);
    }

    [Fact]
    public async Task ACancelledSide_PutsTheOtherBackOnTheList()
    {
        var (yurt, bucak) = await PairAsync();
        await _s.OkAsync("POST", $"/api/matches/{yurt}/cancel", _mert.Token);

        Assert.Equal(HttpStatusCode.NoContent, (await _s.SendAsync("GET", $"/api/matches/{bucak}/opponent", _kaan.Token)).StatusCode);
        Assert.Equal(bucak, Assert.Single(await SearchAsync(_selin.Token)).GetProperty("matchId").GetGuid());
        Assert.Contains("OpponentLost", await _s.Scene.NotificationTypesAsync(_kaan.Token));
        await _s.RunAsync<CleanUpOpponentDataHandler>(h => h.HandleAsync(default));
        Assert.False(await _s.Scene.QueryAsync(c => c.MatchPairings.AnyAsync(p => !p.Matches.Any())));
    }

    [Fact]
    public async Task TheTimeMovesOnBothSides_OnlyByAgreement()
    {
        var (yurt, bucak) = await PairAsync();
        var later = At(120);
        await _s.FailsAsync(HttpStatusCode.Conflict, "match.change_needs_agreement", "PUT", $"/api/matches/{yurt}", _mert.Token,
            new { venueId = _s.VenueId, startsAt = later });
        await _s.OkAsync("PUT", $"/api/matches/{yurt}/change", _ahmet.Token, new { venueId = _s.VenueId, startsAt = later });
        var change = (await PairingAsync(bucak, _kaan.Token)).GetProperty("change");
        Assert.Equal((false, later), (change.GetProperty("byUs").GetBoolean(), change.GetProperty("startsAt").GetDateTimeOffset()));
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "POST", $"/api/matches/{bucak}/change/accept", _emre.Token);
        await _s.OkAsync("POST", $"/api/matches/{bucak}/change/accept", _kaan.Token);

        foreach (var (match, viewer) in new[] { (yurt, _mert.Token), (bucak, _kaan.Token) })
        {
            Assert.Equal(later, (await _s.GetAsync($"/api/matches/{match}", viewer)).GetProperty("startsAt").GetDateTimeOffset());
        }

        Assert.Contains("MatchChanged", await _s.Scene.NotificationTypesAsync(_mert.Token));
    }

    [Fact]
    public async Task TheVenue_IsConfirmedOrReminded_AndTheTwoOrganizersSeeEachOthersPhone()
    {
        var (yurt, bucak) = await PairAsync();
        await _s.OkAsync("PUT", "/api/me/phone", _mert.Token, new { phoneNumber = "0555 111 22 33", showOnRoster = true });
        Assert.Equal("0555 111 22 33", (await PairingAsync(bucak, _kaan.Token)).GetProperty("organizerPhone").GetString());
        Assert.Equal(JsonValueKind.Null, (await PairingAsync(bucak, _selin.Token)).GetProperty("organizerPhone").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await PairingAsync(bucak, _emre.Token)).GetProperty("organizerPhone").ValueKind);

        await _s.FailsAsync(HttpStatusCode.Forbidden, "match.not_venue_booker", "POST", $"/api/matches/{bucak}/venue-booked", _kaan.Token);
        _s.Scene.Clock.Advance(TimeSpan.FromHours(73));
        await _s.RunAsync<SendBookingRemindersHandler>(h => h.HandleAsync(default));
        Assert.Contains("VenueBookingReminder", await _s.Scene.NotificationTypesAsync(_ahmet.Token));
        Assert.DoesNotContain("VenueBookingReminder", await _s.Scene.NotificationTypesAsync(_kaan.Token));
        await _s.OkAsync("POST", $"/api/matches/{yurt}/venue-booked", _ahmet.Token);
        Assert.True((await PairingAsync(bucak, _kaan.Token)).GetProperty("venueIsBooked").GetBoolean());
    }

    [Fact]
    public async Task TheScore_NeedsBothTeams_AndMakesTheRecord()
    {
        var (yurt, bucak) = await PairAsync();
        _s.Scene.Clock.Advance(TimeSpan.FromHours(98));
        await _s.OkAsync("POST", $"/api/matches/{yurt}/complete", _mert.Token, new { scoreA = 5, scoreB = 3 });
        var score = (await PairingAsync(bucak, _kaan.Token)).GetProperty("score");
        Assert.Equal((3, 5, false, false), (score.GetProperty("us").GetInt32(), score.GetProperty("them").GetInt32(), score.GetProperty("byUs").GetBoolean(), score.GetProperty("isAgreed").GetBoolean()));
        var waiting = (await _s.GetAsync("/api/me/home", _kaan.Token)).GetProperty("scoresToApprove")[0];
        Assert.Equal(("Yurt Spor", 3, 5), (waiting.GetProperty("opponentName").GetString(), waiting.GetProperty("us").GetInt32(), waiting.GetProperty("them").GetInt32()));
        Assert.Equal(0, (await _s.GetAsync($"/api/squads/{_yurt}", _emre.Token)).GetProperty("record").GetProperty("won").GetInt32());
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "POST", $"/api/matches/{bucak}/score/approve", _emre.Token);

        // Kaan'a göre skor farklı: kendi maçını kapatırken yazar, bu kez Yurt Spor onaylar.
        await _s.OkAsync("POST", $"/api/matches/{bucak}/complete", _kaan.Token, new { scoreA = 4, scoreB = 5 });
        await _s.OkAsync("POST", $"/api/matches/{yurt}/score/approve", _ahmet.Token);

        var team = await _s.GetAsync($"/api/squads/{_yurt}", _emre.Token);
        Assert.Equal((1, 1), (team.GetProperty("record").GetProperty("played").GetInt32(), team.GetProperty("record").GetProperty("won").GetInt32()));
        var last = team.GetProperty("lastResults")[0];
        Assert.Equal(("Bucak United", 5, 4), (last.GetProperty("opponent").GetProperty("name").GetString(), last.GetProperty("us").GetInt32(), last.GetProperty("them").GetInt32()));
        Assert.Equal(1, (await _s.GetAsync($"/api/squads/{_bucak}", _kaan.Token)).GetProperty("record").GetProperty("lost").GetInt32());

        // Artık eski rakip: doğrudan teklif gider.
        await PostIdAsync($"/api/squads/{_bucak}/offers", _kaan.Token, new { toSquadId = _yurt, venueId = _s.VenueId, startsAt = At(96), teamSize = 2 });
        Assert.Equal("Yurt Spor", (await _s.GetAsync($"/api/squads/{_bucak}/opponents", _kaan.Token)).GetProperty("pastOpponents")[0].GetProperty("squad").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ASilentOpponent_AcceptsTheScoreAfterTwoDays()
    {
        var (yurt, bucak) = await PairAsync();
        _s.Scene.Clock.Advance(TimeSpan.FromHours(98));
        await _s.OkAsync("POST", $"/api/matches/{yurt}/complete", _mert.Token, new { scoreA = 2, scoreB = 2 });
        _s.Scene.Clock.Advance(TimeSpan.FromHours(47));
        await _s.RunAsync<AcceptSilentScoresHandler>(h => h.HandleAsync(default));
        Assert.False((await PairingAsync(bucak, _kaan.Token)).GetProperty("score").GetProperty("isAgreed").GetBoolean());
        _s.Scene.Clock.Advance(TimeSpan.FromHours(1));
        await _s.RunAsync<AcceptSilentScoresHandler>(h => h.HandleAsync(default));
        Assert.True((await PairingAsync(bucak, _kaan.Token)).GetProperty("score").GetProperty("isAgreed").GetBoolean());
        Assert.Equal(1, (await _s.GetAsync($"/api/squads/{_bucak}", _kaan.Token)).GetProperty("record").GetProperty("drawn").GetInt32());
    }

    [Fact]
    public async Task OneMvp_IsVotedByBothTeams()
    {
        var (yurt, bucak) = await PairAsync();
        await _s.AnswerAsync(yurt, _ahmet.Token, coming: true);
        await _s.AnnounceAsync(yurt, _mert.Token, listOpenSpots: false, _ahmet.Id);
        _s.Scene.Clock.Advance(TimeSpan.FromHours(98));
        await _s.OkAsync("POST", $"/api/matches/{yurt}/complete", _mert.Token);
        await _s.OkAsync("PUT", $"/api/matches/{yurt}/attendance", _mert.Token,
            new { entries = new[] { new { playerId = _ahmet.Id, attendance = "Present" } } });

        var early = (await _s.GetAsync($"/api/matches/{yurt}/ratings/mine", _ahmet.Token)).GetProperty("mvp");
        Assert.False(early.GetProperty("canVote").GetBoolean()); // rakip daha tamamlamadı
        Assert.NotEqual(JsonValueKind.Null, early.GetProperty("opensAt").ValueKind);

        await _s.OkAsync("POST", $"/api/matches/{bucak}/complete", _kaan.Token);
        var sheet = (await _s.GetAsync($"/api/matches/{yurt}/ratings/mine", _ahmet.Token)).GetProperty("mvp");
        Assert.True(sheet.GetProperty("canVote").GetBoolean());
        var rival = sheet.GetProperty("candidates").EnumerateArray().Single(c => c.GetProperty("opponentName").GetString() == "Bucak United");
        Assert.Equal("Kaan K.", rival.GetProperty("displayName").GetString());

        foreach (var (match, voter, candidate) in new[] { (yurt, _ahmet.Token, _kaan.Id), (yurt, _mert.Token, _kaan.Id), (bucak, _kaan.Token, _ahmet.Id) })
        {
            await _s.OkAsync("POST", $"/api/matches/{match}/mvp-vote", voter, new { playerId = candidate });
        }

        foreach (var match in new[] { yurt, bucak })
        {
            var winner = Assert.Single((await _s.GetAsync($"/api/matches/{match}", _selin.Token)).GetProperty("mvp").GetProperty("winners").EnumerateArray());
            Assert.Equal("Kaan K.", winner.GetProperty("displayName").GetString());
        }

        Assert.Equal(1, await _s.Scene.QueryAsync(c => c.Matches.Where(m => m.Id == yurt || m.Id == bucak).SelectMany(m => m.Mvps).CountAsync()));
        await _s.RunAsync<RevealDueMvpsHandler>(h => h.HandleAsync(default));
    }

    [Fact]
    public async Task AnAccountThatLeaves_HandsItsMatchOver_AndTheOpponentStays()
    {
        var (yurt, bucak) = await PairAsync();
        await _s.OkAsync("POST", $"/api/squads/{_yurt}/leave", _mert.Token);
        var pairing = await PairingAsync(bucak, _kaan.Token);
        Assert.Equal((yurt, "Ahmet Y."), (pairing.GetProperty("opponentMatchId").GetGuid(), pairing.GetProperty("organizerName").GetString()));
    }

    [Fact]
    public async Task OldOffersAndAdsAreDeleted()
    {
        var ad = await PostAdAsync(_bucak, _kaan.Token);
        var offer = await OfferToAdAsync(ad);
        _s.Scene.Clock.Advance(TimeSpan.FromDays(30));
        await _s.RunAsync<CleanUpOpponentDataHandler>(h => h.HandleAsync(default));
        Assert.True(await _s.Scene.QueryAsync(c => c.SquadOffers.AnyAsync(o => o.Id == offer)));
        _s.Scene.Clock.Advance(TimeSpan.FromDays(5));
        await _s.RunAsync<CleanUpOpponentDataHandler>(h => h.HandleAsync(default));
        Assert.False(await _s.Scene.QueryAsync(c => c.SquadOffers.AnyAsync(o => o.Id == offer)));
        Assert.False(await _s.Scene.QueryAsync(c => c.SquadAds.AnyAsync(a => a.Id == ad)));
    }

    [Fact]
    public async Task ATeamBlockedByTheCaptain_IsNotListed_AndTheReasonIsNotTold()
    {
        var ad = await PostAdAsync(_bucak, _kaan.Token);
        await _s.Scene.QueryAsync(c => c.Database.ExecuteSqlAsync(
            $"INSERT INTO \"UserBlocks\" (\"BlockerId\", \"BlockedId\", \"CreatedAt\") VALUES ({_kaan.Id}, {_ahmet.Id}, {_s.Scene.Clock.GetUtcNow()})"));

        Assert.Empty(await SearchAsync(_ahmet.Token));
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad_offer.unavailable", "POST", $"/api/squads/{_yurt}/offers", _mert.Token,
            new { adId = ad, venueId = _s.VenueId, startsAt = At(96), teamSize = 2 });
    }
}
