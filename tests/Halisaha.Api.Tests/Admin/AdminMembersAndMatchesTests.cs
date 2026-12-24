using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Admin;

/// <summary>
/// Dilim 36b ve 36c uçtan uca, gerçek veritabanıyla: üyeler, maçlar, işlem kaydı ve saha önerisi. Telefon ve e-posta hiçbir panel cevabında yok.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AdminMembersAndMatchesTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Phone = "05329998877";
    private MatchScenario _scene = null!;
    private string _admin = null!;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        var (email, userId, _) = await SessionCookies.RegisterAsync(_scene.Client, fixture.SeededDistrictId);
        await fixture.MakeAdminAsync(userId);
        var login = await SessionCookies.LoginAsync(_scene.Client, email);
        _admin = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Theory]
    [InlineData("GET", "/api/admin/members")]
    [InlineData("GET", "/api/admin/members/3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e")]
    [InlineData("GET", "/api/admin/matches")]
    [InlineData("GET", "/api/admin/matches/3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e")]
    [InlineData("GET", "/api/admin/actions")]
    [InlineData("GET", "/api/admin/venue-suggestions")]
    [InlineData("GET", "/api/admin/venue-suggestions/3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e")]
    [InlineData("POST", "/api/admin/venue-suggestions/3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e/decline")]
    public async Task Panel_IsForAdminsOnly(string method, string url)
    {
        var (_, player) = await _scene.RegisterAsync("Mert", "Kaya");
        var body = method == "POST" ? new { reason = "NotVerified" } : null;

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync(method, url, null, body), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync(method, url, player, body), HttpStatusCode.Forbidden, "auth.forbidden");
        if (url.Contains("3a5c7e9b", StringComparison.Ordinal))
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _scene.SendAsync(method, url, _admin, body)).StatusCode);
        }
    }

    [Fact]
    public async Task Members_AreFoundByName_WithoutPhoneOrEmail()
    {
        var surname = Unique();
        var (userId, token) = await _scene.RegisterAsync("Çağrı", surname);
        Assert.Equal(HttpStatusCode.NoContent,
            (await _scene.SendAsync("PUT", "/api/me/phone", token, new { phoneNumber = Phone, showOnRoster = true })).StatusCode);
        var matchId = await _scene.CreateMatchAsync(token);

        var list = await TextAsync($"/api/admin/members?search=cagri {surname.ToUpperInvariant()}");
        var member = Json(list).GetProperty("items").EnumerateArray().Single();
        Assert.Equal((userId, $"Çağrı {surname}", 1, 0), (member.GetProperty("userId").GetGuid(), member.GetProperty("fullName").GetString(),
            member.GetProperty("organizedMatches").GetInt32(), member.GetProperty("playedMatches").GetInt32()));

        var detail = await TextAsync($"/api/admin/members/{userId}");
        Assert.Equal(1, Json(detail).GetProperty("upcomingMatches").GetInt32());

        var match = await TextAsync($"/api/admin/matches/{matchId}");
        var players = Json(match).GetProperty("players").EnumerateArray().ToList();
        Assert.Equal((userId, true), (players.Single().GetProperty("userId").GetGuid(), players[0].GetProperty("isOrganizer").GetBoolean()));

        var matches = await TextAsync($"/api/admin/matches?memberId={userId}&search={surname}");
        Assert.Equal(matchId, Json(matches).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid());

        var email = await fixture.QueryAsync(c => c.Users.Where(u => u.Id == userId).Select(u => u.Email!).SingleAsync());
        Assert.All([list, detail, match, matches], text =>
        {
            Assert.DoesNotContain(Phone, text, StringComparison.Ordinal);
            Assert.DoesNotContain(email, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("phone", text, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Suspending_MovesTheMember_CancelsTheMatch_AndIsInTheLog()
    {
        var surname = Unique();
        var (userId, token) = await _scene.RegisterAsync("Mert", surname);
        var matchId = await _scene.CreateMatchAsync(token);

        Assert.Equal(HttpStatusCode.OK,
            (await _scene.SendAsync("POST", $"/api/admin/users/{userId}/suspension", _admin, new { note = "gizli iç not" })).StatusCode);

        var list = Json(await TextAsync($"/api/admin/members?search={surname}&status=Suspended"));
        Assert.Equal((1, 0), (list.GetProperty("suspendedCount").GetInt32(), list.GetProperty("activeCount").GetInt32()));
        var history = Json(await TextAsync($"/api/admin/members/{userId}")).GetProperty("suspensions").EnumerateArray().Single();
        Assert.Equal(("gizli iç not", JsonValueKind.Null), (history.GetProperty("note").GetString(), history.GetProperty("liftedAt").ValueKind));

        var cancelled = Json(await TextAsync($"/api/admin/matches?memberId={userId}&when=Cancelled"));
        Assert.Equal((matchId, "Cancelled"), (cancelled.GetProperty("items")[0].GetProperty("id").GetGuid(), cancelled.GetProperty("items")[0].GetProperty("state").GetString()));

        var log = await TextAsync("/api/admin/actions?group=Members&pageSize=100");
        Assert.Contains(Json(log).GetProperty("items").EnumerateArray(), a =>
            a.GetProperty("type").GetString() == "MemberSuspended" && a.GetProperty("userId").GetGuid() == userId
            && a.GetProperty("userName").GetString() == $"Mert {surname}");
        Assert.DoesNotContain("gizli iç not", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Suggestion_BecomesAVenue_AndThePlayerIsTold()
    {
        var name = $"Öneri {Unique()}";
        var (_, player) = await _scene.RegisterAsync("Mert", "Kaya");
        var suggested = await _scene.SendAsync("POST", "/api/venue-suggestions", player, new { name, districtId = fixture.SeededDistrictId, note = "Köprünün altı" });
        Assert.Equal(HttpStatusCode.Created, suggested.StatusCode);
        var id = (await suggested.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", "/api/venue-suggestions", player, new { name = name.ToUpperInvariant(), districtId = fixture.SeededDistrictId }),
            HttpStatusCode.Conflict, "venue_suggestion.already_suggested");
        Assert.True(Json(await TextAsync("/api/admin/overview")).GetProperty("attention").GetProperty("pendingSuggestions").GetInt32() > 0);
        Assert.Contains(Json(await TextAsync("/api/admin/venue-suggestions?status=pending")).EnumerateArray(),
            s => s.GetProperty("id").GetGuid() == id && s.GetProperty("suggestedByName").GetString() == "Mert Kaya");

        // Oyuncu kendi önerisiyle saha açamaz: ekleme ucu Admin'in.
        var body = new
        {
            name, address = "Moda Cd. 1", latitude = 40.98, longitude = 29.03, districtId = fixture.SeededDistrictId, suggestionId = id,
            phone = "+90 216 555 12 34", cover = "Covered", teamSizes = new[] { 7, 6 }, hasShower = true,
        };
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", "/api/venues", player, body), HttpStatusCode.Forbidden, "auth.forbidden");
        var created = await _scene.SendAsync("POST", "/api/venues", _admin, body);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var venueId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", "/api/venues", _admin, body), HttpStatusCode.Conflict, "venue_suggestion.already_decided");

        var venue = Json(await TextAsync($"/api/venues/{venueId}", player));
        Assert.Equal("02165551234", venue.GetProperty("phone").GetString());
        var features = venue.GetProperty("features");
        Assert.Equal(("Covered", true, JsonValueKind.Null),
            (features.GetProperty("cover").GetString(), features.GetProperty("hasShower").GetBoolean(), features.GetProperty("hasParking").ValueKind));
        Assert.Equal([6, 7], features.GetProperty("teamSizes").EnumerateArray().Select(s => s.GetInt32()));

        Assert.Equal("Approved", Json(await TextAsync("/api/me/venue-suggestions", player)).EnumerateArray().Single().GetProperty("status").GetString());
        var news = Json(await TextAsync("/api/me/notifications", player)).EnumerateArray().Single();
        Assert.Equal(("VenueSuggestionApproved", JsonValueKind.Null, JsonValueKind.Null),
            (news.GetProperty("type").GetString(), news.GetProperty("actorName").ValueKind, news.GetProperty("matchId").ValueKind));
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", "/api/venue-suggestions", player, new { name, districtId = fixture.SeededDistrictId }),
            HttpStatusCode.Conflict, "venue_suggestion.already_listed");
        Assert.Contains(Json(await TextAsync("/api/admin/actions?group=Venues&pageSize=100")).GetProperty("items").EnumerateArray(), a =>
            a.GetProperty("type").GetString() == "SuggestionApproved" && a.GetProperty("venueId").GetInt32() == venueId);
    }

    [Fact]
    public async Task DeletingTheAccount_TakesTheSuggestionsOwnerAndNote_ButKeepsTheDecision()
    {
        var (userId, player) = await _scene.RegisterAsync("Mert", "Kaya");
        var (waiting, decided) = ($"Bekleyen {Unique()}", $"Kapanan {Unique()}");
        foreach (var name in new[] { waiting, decided })
        {
            await _scene.SendAsync("POST", "/api/venue-suggestions", player, new { name, districtId = fixture.SeededDistrictId, note = "evimin yanı" });
        }

        var decidedId = await fixture.QueryAsync(c => c.VenueSuggestions.Where(s => s.Name == decided).Select(s => s.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.NoContent,
            (await _scene.SendAsync("POST", $"/api/admin/venue-suggestions/{decidedId}/decline", _admin, new { reason = "NotVerified" })).StatusCode);

        var gone = await _scene.SendAsync("POST", "/api/me/deletion", player, new { password = "halisaha1" });
        Assert.Equal(HttpStatusCode.NoContent, gone.StatusCode);

        var left = await fixture.QueryAsync(c => c.VenueSuggestions.Where(s => s.Name == waiting || s.Name == decided).ToListAsync());
        var kept = Assert.Single(left);
        Assert.Equal((decided, (Guid?)null, (string?)null, VenueSuggestionStatus.NotVerified), (kept.Name, kept.SuggestedById, kept.Note, kept.Status));
        Assert.Equal(HttpStatusCode.NotFound, (await _scene.SendAsync("GET", $"/api/admin/members/{userId}", _admin)).StatusCode);
    }

    private async Task<string> TextAsync(string url, string? token = null)
    {
        var response = await _scene.SendAsync("GET", url, token ?? _admin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    // Yalnızca harf: ad alanı rakam kabul etmese de çalışsın.
    private static string Unique() => string.Concat(Guid.NewGuid().ToString("N").Select(c => (char)(c <= '9' ? c - '0' + 'g' : c)));
}
