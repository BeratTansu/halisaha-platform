using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Requests;

/// <summary>
/// Başvuru, geri çekme ve organizatörün listesi uçtan uca: erişim politikası (Güvenlik dokümanı, endpoint tablosu),
/// hata kodları, dolu maça başvuru (Dilim 8 kararı A) ve "Ad S." görünürlüğü.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ApplicationEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();
    private string _ahmet = null!;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        (_, _ahmet) = await RegisterAsync("Ahmet", "Yılmaz");
        _matchId = await CreateMatchAsync(_ahmet, teamSize: 7, external: 2);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Anonymous_Is401_OnEveryEndpoint()
    {
        foreach (var (method, url) in new[]
                 {
                     ("POST", $"/api/matches/{_matchId}/applications"),
                     ("GET", $"/api/matches/{_matchId}/requests"),
                     ("POST", $"/api/matches/{_matchId}/requests/{Guid.NewGuid()}/withdraw"),
                     ("POST", $"/api/matches/{_matchId}/requests/{Guid.NewGuid()}/accept"),
                     ("POST", $"/api/matches/{_matchId}/requests/{Guid.NewGuid()}/reject"),
                     ("POST", $"/api/matches/{_matchId}/leave"),
                     ("POST", $"/api/matches/{_matchId}/cancel"),
                     ("PUT", $"/api/matches/{_matchId}/capacity"),
                 })
        {
            await AssertProblemAsync(await SendAsync(method, url, token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }
    }

    [Fact]
    public async Task Apply_Is201_AndTheOrganizerSeesMertK_ButMertCannotSeeTheList()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");

        var response = await ApplyAsync(mert, _matchId);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var created = await ReadJsonAsync(response);
        Assert.Equal(["id"], Names(created.RootElement));
        var requestId = created.RootElement.GetProperty("id").GetGuid();

        var list = await SendAsync("GET", $"/api/matches/{_matchId}/requests", _ahmet);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var raw = await list.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(raw);
        var item = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(["appliedAt", "id", "player", "type"], Names(item));
        Assert.Equal("Application", item.GetProperty("type").GetString()); // Dilim 10: davetler de bu listede
        Assert.Equal(requestId, item.GetProperty("id").GetGuid());
        Assert.Equal(["displayName", "position", "rating", "reliability", "skillLevel"], Names(item.GetProperty("player")));
        // Dilim 9 (karar 2A): özet listede; Mert yeni, eşiklerin altında: null. Sayımların kendisi Infrastructure testlerinde.
        Assert.Equal(JsonValueKind.Null, item.GetProperty("player").GetProperty("rating").ValueKind);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("player").GetProperty("reliability").ValueKind);
        Assert.Equal("Mert K.", item.GetProperty("player").GetProperty("displayName").GetString());
        Assert.Equal("Forward", item.GetProperty("player").GetProperty("position").GetString());
        Assert.DoesNotContain("Kaya", raw);

        await AssertProblemAsync(await SendAsync("GET", $"/api/matches/{_matchId}/requests", mert), HttpStatusCode.Forbidden, "match.not_organizer");
    }

    [Fact]
    public async Task Apply_Twice_Is409_AndTheOrganizerCannotApplyToHisOwnMatch()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        await ApplyAsync(mert, _matchId);

        await AssertProblemAsync(await ApplyAsync(mert, _matchId), HttpStatusCode.Conflict, "request.pending_exists");
        await AssertProblemAsync(await ApplyAsync(_ahmet, _matchId), HttpStatusCode.Conflict, "match.already_participant");
    }

    [Fact]
    public async Task Apply_ToAFullMatch_Is201()
    {
        var full = await CreateMatchAsync(_ahmet, teamSize: 2, external: 3); // organizatör + 3 dışarıdan = dolu
        var (_, mert) = await RegisterAsync("Mert", "Kaya");

        Assert.Equal(HttpStatusCode.Created, (await ApplyAsync(mert, full)).StatusCode);
    }

    [Fact]
    public async Task Apply_WithoutAProfile_Is403()
    {
        var (userId, token) = await RegisterAsync("Platform", "Admin");
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == userId).ExecuteDeleteAsync());

        await AssertProblemAsync(await ApplyAsync(token, _matchId), HttpStatusCode.Forbidden, "match.player_profile_required");
    }

    [Fact]
    public async Task UnknownMatch_Is404_OnEveryEndpoint()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        var unknown = Guid.NewGuid();

        await AssertProblemAsync(await ApplyAsync(mert, unknown), HttpStatusCode.NotFound, "match.not_found");
        await AssertProblemAsync(await SendAsync("GET", $"/api/matches/{unknown}/requests", mert), HttpStatusCode.NotFound, "match.not_found");
        await AssertProblemAsync(await WithdrawAsync(mert, unknown, Guid.NewGuid()), HttpStatusCode.NotFound, "match.not_found");
        await AssertProblemAsync(await SendAsync("POST", $"/api/matches/{unknown}/leave", mert), HttpStatusCode.NotFound, "match.not_found");
        await AssertProblemAsync(await SendAsync("POST", $"/api/matches/{unknown}/cancel", mert), HttpStatusCode.NotFound, "match.not_found");
        await AssertProblemAsync(await SendAsync("PUT", $"/api/matches/{unknown}/capacity", mert, new { teamSize = 5, externalPlayerCount = 0 }),
            HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task Withdraw_OnlyByTheApplicant_ThenTheListIsEmpty_AndASecondTryIs409()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        var requestId = await ApplyAndReadIdAsync(mert, _matchId);

        await AssertProblemAsync(await WithdrawAsync(_ahmet, _matchId, requestId), HttpStatusCode.Forbidden, "request.not_creator");
        Assert.Equal(HttpStatusCode.NoContent, (await WithdrawAsync(mert, _matchId, requestId)).StatusCode);
        await AssertProblemAsync(await WithdrawAsync(mert, _matchId, requestId), HttpStatusCode.Conflict, "request.not_pending");

        using var list = await ReadJsonAsync(await SendAsync("GET", $"/api/matches/{_matchId}/requests", _ahmet));
        Assert.Empty(list.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task Withdraw_UnderAnotherMatchesUrl_Is404()
    {
        var other = await CreateMatchAsync(_ahmet, teamSize: 7, external: 2);
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        var requestId = await ApplyAndReadIdAsync(mert, _matchId);

        await AssertProblemAsync(await WithdrawAsync(mert, other, requestId), HttpStatusCode.NotFound, "request.not_found");
    }

    // ---- kabul ve ret ----

    [Fact]
    public async Task Accept_ByTheOrganizer_Is204_AndMertIsInTheRoster_ButMertCannotAcceptHimself()
    {
        var (mertId, mert) = await RegisterAsync("Mert", "Kaya");
        var requestId = await ApplyAndReadIdAsync(mert, _matchId);

        await AssertProblemAsync(await RespondAsync(mert, _matchId, requestId, "accept"), HttpStatusCode.Forbidden, "request.not_responder");
        Assert.Equal(HttpStatusCode.NoContent, (await RespondAsync(_ahmet, _matchId, requestId, "accept")).StatusCode);

        Assert.Contains(mertId, await RosterAsync(_matchId));
        using var list = await ReadJsonAsync(await SendAsync("GET", $"/api/matches/{_matchId}/requests", _ahmet));
        Assert.Empty(list.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task Reject_Is204_ThenMertCannotApplyAgain_AndASecondAnswerIs409()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        var requestId = await ApplyAndReadIdAsync(mert, _matchId);

        Assert.Equal(HttpStatusCode.NoContent, (await RespondAsync(_ahmet, _matchId, requestId, "reject")).StatusCode);

        await AssertProblemAsync(await ApplyAsync(mert, _matchId), HttpStatusCode.Conflict, "request.rejected_before");
        await AssertProblemAsync(await RespondAsync(_ahmet, _matchId, requestId, "accept"), HttpStatusCode.Conflict, "request.not_pending");
    }

    [Fact]
    public async Task TwoAcceptsSentTogetherForTheLastSpot_OneIs204_TheOtherIs409Full_AndTheRosterHoldsTwo()
    {
        var lastSpot = await CreateMatchAsync(_ahmet, teamSize: 2, external: 2); // Ahmet + 2 dışarıdan + 1 boş yer
        var (mertId, mert) = await RegisterAsync("Mert", "Kaya");
        var (emreId, emre) = await RegisterAsync("Emre", "Demir");
        var mertsRequest = await ApplyAndReadIdAsync(mert, lastSpot);
        var emresRequest = await ApplyAndReadIdAsync(emre, lastSpot);

        var responses = await Task.WhenAll(
            RespondAsync(_ahmet, lastSpot, mertsRequest, "accept"),
            RespondAsync(_ahmet, lastSpot, emresRequest, "accept"));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "match.full");
        var roster = await RosterAsync(lastSpot);
        Assert.Equal(2, roster.Count);
        Assert.Single(roster.Intersect([mertId, emreId]));
    }

    // ---- organizatör işleri ve ayrılma ----

    [Fact]
    public async Task FullMatch_EmreWaits_MertLeaves_AhmetAcceptsEmre() // Dilim 8 kararı A, uçtan uca
    {
        var match = await CreateMatchAsync(_ahmet, teamSize: 2, external: 2); // Ahmet + 2 dışarıdan + 1 yer
        var (mertId, mert) = await RegisterAsync("Mert", "Kaya");
        var (emreId, emre) = await RegisterAsync("Emre", "Demir");
        Assert.Equal(HttpStatusCode.NoContent, (await RespondAsync(_ahmet, match, await ApplyAndReadIdAsync(mert, match), "accept")).StatusCode);
        var emresRequest = await ApplyAndReadIdAsync(emre, match); // maç dolu, başvuru bekler

        await AssertProblemAsync(await RespondAsync(_ahmet, match, emresRequest, "accept"), HttpStatusCode.Conflict, "match.full");
        await AssertProblemAsync(await SendAsync("POST", $"/api/matches/{match}/leave", _ahmet), HttpStatusCode.Conflict, "match.organizer_cannot_withdraw");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("POST", $"/api/matches/{match}/leave", mert)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await RespondAsync(_ahmet, match, emresRequest, "accept")).StatusCode);

        var roster = await RosterAsync(match);
        Assert.Contains(emreId, roster);
        Assert.DoesNotContain(mertId, roster);
    }

    [Fact]
    public async Task Cancel_OnlyByTheOrganizer_Once_AndTheDetailSaysCancelled()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");

        await AssertProblemAsync(await SendAsync("POST", $"/api/matches/{_matchId}/cancel", mert), HttpStatusCode.Forbidden, "match.not_organizer");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("POST", $"/api/matches/{_matchId}/cancel", _ahmet)).StatusCode);
        await AssertProblemAsync(await SendAsync("POST", $"/api/matches/{_matchId}/cancel", _ahmet), HttpStatusCode.Conflict, "match.not_open");

        using var detail = await ReadJsonAsync(await SendAsync("GET", $"/api/matches/{_matchId}", mert));
        Assert.Equal("Cancelled", detail.RootElement.GetProperty("state").GetString());
        await AssertProblemAsync(await ApplyAsync(mert, _matchId), HttpStatusCode.Conflict, "match.not_open");
    }

    [Fact]
    public async Task Capacity_MissingField400_BadTeamSize400_BelowRoster409_Valid204()
    {
        var url = $"/api/matches/{_matchId}/capacity";

        using var missing = await AssertProblemAsync(await SendAsync("PUT", url, _ahmet, new { teamSize = 5 }), HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal(["externalPlayerCount"], Names(missing.RootElement.GetProperty("errors")));
        await AssertProblemAsync(await SendAsync("PUT", url, _ahmet, new { teamSize = 12, externalPlayerCount = 0 }), HttpStatusCode.BadRequest, "match.invalid_team_size");
        await AssertProblemAsync(await SendAsync("PUT", url, _ahmet, new { teamSize = 2, externalPlayerCount = 4 }), HttpStatusCode.Conflict, "match.capacity_exceeded");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync("PUT", url, _ahmet, new { teamSize = 5, externalPlayerCount = 3 })).StatusCode);

        using var detail = await ReadJsonAsync(await SendAsync("GET", $"/api/matches/{_matchId}", _ahmet));
        var root = detail.RootElement;
        Assert.Equal((10, 5, 6), (root.GetProperty("capacity").GetInt32(), root.GetProperty("teamSize").GetInt32(), root.GetProperty("missingPlayers").GetInt32()));
    }

    // ---- kadro ----

    [Fact]
    public async Task Roster_AnyPlayerSeesEveryoneAsNameInitial_OrganizerFirst()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        var (_, stranger) = await RegisterAsync("Selin", "Aydın");
        await RespondAsync(_ahmet, _matchId, await ApplyAndReadIdAsync(mert, _matchId), "accept");

        var response = await SendAsync("GET", $"/api/matches/{_matchId}/roster", stranger);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(raw);
        Assert.Equal(["externalPlayerCount", "guests", "lineup", "playedLineup", "players"], Names(json.RootElement));
        Assert.Equal(2, json.RootElement.GetProperty("externalPlayerCount").GetInt32());
        // Dilim 17: adsız +1'ler; alanları yalnızca Id, ad (yok) ve pozisyon (yok).
        var guests = json.RootElement.GetProperty("guests").EnumerateArray().ToList();
        Assert.Equal(2, guests.Count);
        Assert.Equal(["displayName", "id", "position"], Names(guests[0]));
        Assert.All(guests, g => Assert.Equal(JsonValueKind.Null, g.GetProperty("displayName").ValueKind));
        var players = json.RootElement.GetProperty("players").EnumerateArray().ToList();
        Assert.Equal(
            ["displayName", "friendId", "friendRequestSent", "isMe", "isOrganizer", "jersey", "participationId", "phone", "playerId", "position"],
            Names(players[0]));
        Assert.All(players, p => Assert.Equal(JsonValueKind.Null, p.GetProperty("phone").ValueKind)); // G2: Selin kadroda değil
        // Dilim 26 Parti 2: kadro kartı yalnızca kadrodakilere; Selin kadroda değil, katılım görmez.
        Assert.All(players, p => Assert.Equal(JsonValueKind.Null, p.GetProperty("participationId").ValueKind));
        Assert.Equal(["Ahmet Y.", "Mert K."], players.Select(p => p.GetProperty("displayName").GetString()));
        Assert.All(players, p => Assert.False(p.GetProperty("isMe").GetBoolean())); // Selin kadroda değil
        Assert.True(players[0].GetProperty("isOrganizer").GetBoolean());
        Assert.DoesNotContain("Yılmaz", raw);
        Assert.DoesNotContain("Kaya", raw);
    }

    [Fact]
    public async Task Roster_IsMe_IsTrueOnlyOnTheCallersOwnRow() // Dilim 13
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        await RespondAsync(_ahmet, _matchId, await ApplyAndReadIdAsync(mert, _matchId), "accept");

        foreach (var (token, me) in new[] { (mert, "Mert K."), (_ahmet, "Ahmet Y.") })
        {
            using var json = await ReadJsonAsync(await SendAsync("GET", $"/api/matches/{_matchId}/roster", token));
            var mine = json.RootElement.GetProperty("players").EnumerateArray()
                .Where(p => p.GetProperty("isMe").GetBoolean()).Select(p => p.GetProperty("displayName").GetString());
            Assert.Equal([me], mine);
        }
    }

    [Fact]
    public async Task Viewer_FollowsMert_FromApplyToWithdraw_AndShowsNobodyElsesRequest() // Dilim 13
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        var (_, selin) = await RegisterAsync("Selin", "Aydın");

        Assert.Equal(("None", null, "Apply"), await ViewerAsync(mert));

        var applicationId = await ApplyAndReadIdAsync(mert, _matchId);

        Assert.Equal(("Applicant", applicationId, "Withdraw"), await ViewerAsync(mert));
        Assert.Equal(("None", null, "Apply"), await ViewerAsync(selin));       // Mert'in başvurusu Selin'e görünmez
        Assert.Equal(("Organizer", null, "Manage"), await ViewerAsync(_ahmet)); // başvurular Yönet ekranında (Dilim 14)

        // Düğmenin verdiği requestId gerçekten geri çekmeye yarıyor.
        Assert.Equal(HttpStatusCode.NoContent, (await WithdrawAsync(mert, _matchId, applicationId)).StatusCode);
        Assert.Equal(("None", null, "Apply"), await ViewerAsync(mert));

        // Kabul edilince: kadroda, ayrılabilir.
        await RespondAsync(_ahmet, _matchId, await ApplyAndReadIdAsync(mert, _matchId), "accept");
        Assert.Equal(("Participant", null, "Leave"), await ViewerAsync(mert));
    }

    [Fact]
    public async Task Viewer_AfterARejection_HasNoButton()
    {
        var (_, mert) = await RegisterAsync("Mert", "Kaya");
        await RespondAsync(_ahmet, _matchId, await ApplyAndReadIdAsync(mert, _matchId), "reject");

        Assert.Equal(("Rejected", null, ""), await ViewerAsync(mert));
    }

    private async Task<(string? Relation, Guid? RequestId, string Actions)> ViewerAsync(string token)
    {
        using var json = await ReadJsonAsync(await SendAsync("GET", $"/api/matches/{_matchId}", token));
        var viewer = json.RootElement.GetProperty("viewer");
        var requestId = viewer.GetProperty("requestId");
        return (
            viewer.GetProperty("relation").GetString(),
            requestId.ValueKind == JsonValueKind.Null ? null : requestId.GetGuid(),
            // Dizi değil metin: tuple içindeki dizi referansla karşılaştırılırdı.
            string.Join(",", viewer.GetProperty("actions").EnumerateArray().Select(a => a.GetString())));
    }

    [Fact]
    public async Task Roster_Anonymous401_UnknownMatch404()
    {
        await AssertProblemAsync(await SendAsync("GET", $"/api/matches/{_matchId}/roster", token: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await AssertProblemAsync(await SendAsync("GET", $"/api/matches/{Guid.NewGuid()}/roster", _ahmet), HttpStatusCode.NotFound, "match.not_found");
    }

    // ---- yardımcılar ----

    private Task<HttpResponseMessage> RespondAsync(string token, Guid matchId, Guid requestId, string answer) =>
        SendAsync("POST", $"/api/matches/{matchId}/requests/{requestId}/{answer}", token);

    private Task<List<Guid>> RosterAsync(Guid matchId) => fixture.QueryAsync(context =>
        context.Set<MatchParticipation>().Where(p => p.MatchId == matchId).Select(p => p.PlayerId).ToListAsync());

    private Task<HttpResponseMessage> ApplyAsync(string token, Guid matchId) =>
        SendAsync("POST", $"/api/matches/{matchId}/applications", token);

    private async Task<Guid> ApplyAndReadIdAsync(string token, Guid matchId)
    {
        var response = await ApplyAsync(token, matchId);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> WithdrawAsync(string token, Guid matchId, Guid requestId) =>
        SendAsync("POST", $"/api/matches/{matchId}/requests/{requestId}/withdraw", token);

    private async Task<Guid> CreateMatchAsync(string token, int teamSize, int external)
    {
        var venueId = await fixture.QueryAsync(async context =>
        {
            var venue = new Venue($"Saha {Guid.NewGuid():N}", "Moda Cd. 1", 40.98, 29.03, fixture.SeededDistrictId);
            context.Venues.Add(venue);
            await context.SaveChangesAsync();
            return venue.Id;
        });
        var response = await SendAsync("POST", "/api/matches", token, new
        {
            venueId, type = "Mixed", startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize, externalPlayerCount = external,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<(Guid UserId, string Token)> RegisterAsync(string firstName, string lastName)
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName,
            lastName,
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private Task<HttpResponseMessage> SendAsync(string method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return _client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await ReadJsonAsync(response);
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        return json;
    }

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name).Order()];
}
