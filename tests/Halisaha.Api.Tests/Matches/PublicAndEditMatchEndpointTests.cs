using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Matches;

/// <summary>Girişsiz maç sayfası (Dilim 37), pozisyonun ilk başvuruda sorulması ve maçı düzenleme (Dilim 38) uçtan uca.</summary>
[Collection(ApiCollection.Name)]
public sealed class PublicAndEditMatchEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Phone = "05551112233";
    private MatchScenario _scene = null!;
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private Guid _matchId;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        _ahmet = await _scene.RegisterAsync("Ahmetcan", "Yılmazoğlu");
        _mert = await _scene.RegisterAsync("Mertcan", "Kayaoğlu");
        _matchId = await _scene.CreateMatchAsync(_ahmet.Token, teamSize: 3);
        await _scene.JoinAsync(_matchId, _ahmet.Token, _mert.Token);
        await EditAsync(_ahmet.Token, description: "Ahmetcan'ı ara: 0555 111 22 33", price: 200);
        await _scene.QueryAsync(c => c.Matches.Where(m => m.Id == _matchId).Select(m => m.Venue!)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Phone, Phone)));
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task WithoutSigningIn_WhenWhereAndHowManyAreMissing_ButNoPerson()
    {
        var response = await _scene.SendAsync("GET", $"/api/public/matches/{_matchId}", token: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        var match = JsonDocument.Parse(text).RootElement;
        Assert.Equal(("Open", 4, 3, 200), (match.GetProperty("state").GetString(), match.GetProperty("missingPlayers").GetInt32(),
            match.GetProperty("teamSize").GetInt32(), match.GetProperty("pricePerPlayer").GetInt32()));

        // Alan listesi birebir: yeni bir alan buraya bilerek eklenmeli. Kişi, kadro, açıklama ve telefon yok.
        Assert.Equal(["type", "state", "startsAt", "capacity", "teamSize", "missingPlayers", "pricePerPlayer", "venue"], match.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["name", "address", "district", "province", "latitude", "longitude", "features"], match.GetProperty("venue").EnumerateObject().Select(p => p.Name));
        // Numaranın tamamı aranır: rastgele saha adında "555" kendiliğinden geçebiliyor.
        foreach (var secret in new[] { "Ahmetcan", "Mertcan", "Yılmazoğlu", Phone, "111 22 33", _ahmet.Id.ToString(), _mert.Id.ToString() })
        {
            Assert.DoesNotContain(secret, System.Text.RegularExpressions.Regex.Unescape(text), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Misafirin araması: üyenin gördüğü maç, ama kimin açtığı, arkadaşlar, rozet ve takım yok.</summary>
    [Fact]
    public async Task AGuestSearchesByDistrict_AndTheCardsCarryNoPerson()
    {
        // Kendi ilçesi: ortak ilçede öteki testlerin maçları ilk sayfayı doldurabiliyor.
        var districtId = await _scene.QueryAsync(async c =>
        {
            var used = c.Venues.Select(v => v.DistrictId);
            var free = await c.Districts.Where(d => !used.Contains(d.Id)).OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
            await c.Matches.Where(m => m.Id == _matchId).Select(m => m.Venue!).ExecuteUpdateAsync(s => s.SetProperty(v => v.DistrictId, free));
            return free;
        });

        var response = await _scene.SendAsync("POST", "/api/public/matches/search", null, new { districtId });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        var card = JsonDocument.Parse(text).RootElement.GetProperty("items").EnumerateArray().Single();
        Assert.Equal(_matchId, card.GetProperty("id").GetGuid());

        // Alan listesi birebir: takım adı serbest metin olduğu için o da yok.
        Assert.Equal(["id", "type", "startsAt", "capacity", "teamSize", "missingPlayers", "venue", "distanceKm", "pricePerPlayer", "tempo"], card.EnumerateObject().Select(p => p.Name));
        foreach (var secret in new[] { "Ahmetcan", "Mertcan", _ahmet.Id.ToString(), _mert.Id.ToString() })
        {
            Assert.DoesNotContain(secret, System.Text.RegularExpressions.Regex.Unescape(text), StringComparison.OrdinalIgnoreCase);
        }

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", "/api/public/matches/search", null, new { }), HttpStatusCode.BadRequest, "match.search_area_required");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", "/api/matches/search", null, new { districtId }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task TheGuestEndpoints_ShareAnIpQuota()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:PublicMatch:PermitLimit", "1"));
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/public/matches/{_matchId}")).StatusCode);
        using var body = System.Net.Http.Json.JsonContent.Create(new { districtId = 1 });
        await MatchScenario.AssertProblemAsync(await client.PostAsync("/api/public/matches/search", body), HttpStatusCode.TooManyRequests, "system.rate_limited");
    }

    [Fact]
    public async Task TheRestStaysClosed_AndAnUnknownMatchIs404()
    {
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", $"/api/public/matches/{Guid.NewGuid()}", null), HttpStatusCode.NotFound, "match.not_found");
        foreach (var path in new[] { "", "/roster", "/messages", "/applications" })
        {
            await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", $"/api/matches/{_matchId}{path}", null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", $"/api/matches/{_matchId}", null, new { }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("PUT", "/api/me/position", null, new { position = "Forward" }), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task APlayerWhoSkippedThePosition_IsAskedOnTheFirstApplication()
    {
        var emre = await RegisterShortAsync();

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{_matchId}/applications", emre), HttpStatusCode.Conflict, "profile.position_required");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", "/api/me/position", emre, new { position = "Goalkeeper" })).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/applications", emre)).StatusCode);
        using var me = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me", emre));
        var profile = me.RootElement.GetProperty("profile");
        Assert.Equal(("Goalkeeper", false), (profile.GetProperty("preferredPosition").GetString(), profile.GetProperty("needsPosition").GetBoolean()));
    }

    [Fact]
    public async Task Editing_ChangesTheMatch_TellsTheRosterAndTheWaiting_AndKeepsTheRoster()
    {
        var emre = await _scene.RegisterAsync("Emre", "Demir");
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{_matchId}/applications", emre.Token)).StatusCode);
        var newStart = _scene.Clock.GetUtcNow().AddDays(1);

        Assert.Equal(HttpStatusCode.NoContent, (await EditAsync(_ahmet.Token, startsAt: newStart, description: "Üst saha", price: 200)).StatusCode);

        using var detail = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{_matchId}", _mert.Token));
        Assert.Equal("Üst saha", detail.RootElement.GetProperty("description").GetString());
        Assert.InRange(detail.RootElement.GetProperty("startsAt").GetDateTimeOffset(), newStart.AddMilliseconds(-1), newStart.AddMilliseconds(1));
        foreach (var token in new[] { _mert.Token, emre.Token })
        {
            Assert.Contains("MatchChanged", await NewsAsync(token));
        }

        Assert.DoesNotContain("MatchChanged", await NewsAsync(_ahmet.Token));
    }

    [Fact]
    public async Task OnlyTheOrganizerEdits_AndNotAfterTheStart()
    {
        await MatchScenario.AssertProblemAsync(await EditAsync(_mert.Token), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(await EditAsync(_ahmet.Token, venueId: int.MaxValue), HttpStatusCode.BadRequest, "match.venue_not_found");
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        await MatchScenario.AssertProblemAsync(await EditAsync(_ahmet.Token, startsAt: _scene.Clock.GetUtcNow().AddDays(1)), HttpStatusCode.Conflict, "match.started");
    }

    private async Task<HttpResponseMessage> EditAsync(string token, DateTimeOffset? startsAt = null, string? description = null, int? price = null, int? venueId = null)
    {
        var current = await _scene.QueryAsync(c => c.Matches.Where(m => m.Id == _matchId).Select(m => new { m.VenueId, m.StartsAt }).SingleAsync());
        return await _scene.SendAsync("PUT", $"/api/matches/{_matchId}", token,
            new { venueId = venueId ?? current.VenueId, startsAt = startsAt ?? current.StartsAt, description, pricePerPlayer = price });
    }

    private async Task<string> RegisterShortAsync()
    {
        var response = await _scene.SendAsync("POST", "/api/auth/register", null, new
        {
            email = $"{Guid.NewGuid():N}@test.local", password = "halisaha1", firstName = "Emre", lastName = "Koç", preferredDistrictId = fixture.SeededDistrictId, isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<string> NewsAsync(string token) => await (await _scene.SendAsync("GET", "/api/me/notifications", token)).Content.ReadAsStringAsync();
}
