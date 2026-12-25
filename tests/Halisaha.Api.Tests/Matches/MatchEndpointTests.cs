using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Matches;

/// <summary>
/// <c>POST /api/matches</c> uçtan uca: hata önceliği (şekil 400 → kim 401/403 → saha 400/409 → domain 400),
/// organizatörün token'dan gelmesi (gövdedeki yabancı alan yok sayılır) ve başlangıcın UTC saklanması.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MatchEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/matches";

    private readonly HttpClient _client = fixture.Factory.CreateClient();
    private Guid _playerId;
    private string _playerToken = null!;
    private int _venueId;

    public async Task InitializeAsync()
    {
        (_playerId, _playerToken) = await RegisterAsync();
        _venueId = await AddVenueAsync(active: true);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Anonymous_Is401()
    {
        await AssertProblemAsync(await PostAsync(token: null, ValidBody()), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task UserWithoutPlayerProfile_Is403()
    {
        var (userId, token) = await RegisterAsync();
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == userId).ExecuteDeleteAsync());

        await AssertProblemAsync(await PostAsync(token, ValidBody()), HttpStatusCode.Forbidden, "match.player_profile_required");
    }

    [Fact]
    public async Task Player_Is201_WithLocationAndId_AndIsTheOrganizerAndFirstParticipant()
    {
        var stranger = Guid.NewGuid();
        var body = new
        {
            venueId = _venueId, type = "Mixed", startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize = 7, externalPlayerCount = 2,
            organizerUserId = stranger, id = Guid.NewGuid(), status = "Cancelled", // yabancı alanlar yok sayılır
        };

        var response = await PostAsync(_playerToken, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        Assert.Equal(["id"], Names(json.RootElement));
        var id = json.RootElement.GetProperty("id").GetGuid();
        Assert.Equal($"/api/matches/{id}", response.Headers.Location?.AbsolutePath);

        var match = await LoadAsync(id);
        Assert.Equal(_playerId, match.OrganizerUserId);
        Assert.Equal(_playerId, Assert.Single(match.Participations).PlayerId);
        Assert.Equal(_venueId, match.VenueId);
        Assert.Equal(Halisaha.Domain.Enums.MatchStatus.Open, match.Status);
    }

    [Fact]
    public async Task StartWithIstanbulOffset_IsStoredAsTheSameInstantInUtc()
    {
        var istanbul = new DateTimeOffset(DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(3).AddHours(20), DateTimeKind.Unspecified), TimeSpan.FromHours(3));

        var response = await PostAsync(_playerToken, ValidBody(startsAt: istanbul));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        var match = await LoadAsync(json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(TimeSpan.Zero, match.StartsAt.Offset);
        Assert.Equal(istanbul, match.StartsAt);              // aynı an
        Assert.Equal(17, match.StartsAt.Hour);               // 20:00 +03:00 = 17:00Z
    }

    [Fact]
    public async Task InactiveVenue_Is409()
    {
        var venueId = await AddVenueAsync(active: false);

        await AssertProblemAsync(await PostAsync(_playerToken, ValidBody(venueId: venueId)), HttpStatusCode.Conflict, "match.venue_inactive");
    }

    [Fact]
    public async Task UnknownVenue_Is400()
    {
        await AssertProblemAsync(await PostAsync(_playerToken, ValidBody(venueId: int.MaxValue)), HttpStatusCode.BadRequest, "match.venue_not_found");
    }

    [Fact]
    public async Task MissingStartsAt_Is400_OnThatField()
    {
        var body = new { venueId = _venueId, type = "Mixed", teamSize = 7 };

        using var json = await AssertProblemAsync(await PostAsync(_playerToken, body), HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal(["startsAt"], Names(json.RootElement.GetProperty("errors")));
    }

    [Fact]
    public async Task UnknownTypeName_Is400()
    {
        var body = new { venueId = _venueId, type = "Basketball", startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize = 7 };

        var response = await PostAsync(_playerToken, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task MoreThan30DaysAhead_Is400()
    {
        var response = await PostAsync(_playerToken, ValidBody(startsAt: DateTimeOffset.UtcNow.AddDays(31)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "match.start_too_far");
    }

    [Fact]
    public async Task StartInThePast_Is400()
    {
        var response = await PostAsync(_playerToken, ValidBody(startsAt: DateTimeOffset.UtcNow.AddHours(-1)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "match.start_in_past");
    }

    // ---- detay ----

    [Fact]
    public async Task Detail_Anonymous401()
    {
        var response = await _client.GetAsync($"{Url}/{Guid.NewGuid()}");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task Detail_UnknownMatch404()
    {
        await AssertProblemAsync(await GetAsync($"{Url}/{Guid.NewGuid()}", _playerToken), HttpStatusCode.NotFound, "match.not_found");
    }

    [Fact]
    public async Task Detail_IdThatIsNotAGuid_DoesNotMatchTheRoute_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync($"{Url}/abc", _playerToken)).StatusCode);
    }

    [Fact]
    public async Task Detail_FollowsTheCreatedLocation_AndAnotherPlayerSeesTheComputedFields()
    {
        var istanbul = new DateTimeOffset(DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(3).AddHours(20), DateTimeKind.Unspecified), TimeSpan.FromHours(3));
        var created = await PostAsync(_playerToken, ValidBody(startsAt: istanbul));
        var (_, otherToken) = await RegisterAsync();

        var response = await GetAsync(created.Headers.Location!.AbsolutePath, otherToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(raw);
        var root = json.RootElement;
        Assert.Equal(["capacity", "description", "id", "missingPlayers", "mvp", "organizer", "pricePerPlayer", "squad", "startsAt", "state", "teamSize", "tempo", "type", "venue", "viewer", "weekly"], Names(root));
        Assert.Equal(JsonValueKind.Null, root.GetProperty("mvp").ValueKind); // Dilim 22: açıklanmadı
        Assert.Equal(JsonValueKind.Null, root.GetProperty("pricePerPlayer").ValueKind); // Dilim 34: yazılmadı, 0 değil
        Assert.Equal("Mixed", root.GetProperty("type").GetString());
        Assert.Equal("Open", root.GetProperty("state").GetString());
        Assert.Equal(11, root.GetProperty("missingPlayers").GetInt32()); // 14 - (2 dışarıdan + organizatör)
        Assert.Equal("Mert K.", root.GetProperty("organizer").GetProperty("displayName").GetString());
        Assert.Equal(["displayName"], Names(root.GetProperty("organizer")));
        Assert.Equal(_venueId, root.GetProperty("venue").GetProperty("id").GetInt32());
        Assert.Equal("Kramponsuz gelmeyin.", root.GetProperty("description").GetString());

        // Dilim 13: viewer yalnızca isteyenin durumu. Bu oyuncunun maçla ilişkisi yok: başvurabilir.
        var viewer = root.GetProperty("viewer");
        Assert.Equal(["actions", "relation", "requestId"], Names(viewer));
        Assert.Equal("None", viewer.GetProperty("relation").GetString());
        Assert.Equal(JsonValueKind.Null, viewer.GetProperty("requestId").ValueKind);
        Assert.Equal(["Apply"], viewer.GetProperty("actions").EnumerateArray().Select(a => a.GetString()));

        // 20:00 İstanbul → cevapta aynı an, UTC: "…T17:00:00+00:00".
        var startsAt = root.GetProperty("startsAt").GetDateTimeOffset();
        Assert.Equal((istanbul, TimeSpan.Zero), (startsAt, startsAt.Offset));

        Assert.DoesNotContain("Kaya", raw); // tam soyadı yok
        Assert.DoesNotContain("@test.local", raw); // e-posta yok
    }

    private Task<HttpResponseMessage> GetAsync(string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return _client.SendAsync(request);
    }

    [Theory]
    [InlineData("Mixed", 14, 11)]       // 7'ye 7, iki takım platformdan: 14 − (sen + 2) = 11 eksik
    [InlineData("WithOpponent", 7, 4)]  // 7'ye 7, rakip dışarıdan: yalnızca bizim takım, 7 − (sen + 2) = 4 eksik
    public async Task TeamSize_DecidesTheCapacity_ByMatchType(string type, int capacity, int missing)
    {
        var response = await PostAsync(_playerToken, new
        {
            venueId = _venueId, type, startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize = 7, externalPlayerCount = 2,
        });
        using var created = await ReadJsonAsync(response);

        var match = await LoadAsync(created.RootElement.GetProperty("id").GetGuid());
        Assert.Equal((capacity, 7, missing), (match.Capacity, match.TeamSize, match.MissingPlayers));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    public async Task TeamSize_OutOfRange_Is400(int teamSize)
    {
        var body = new { venueId = _venueId, type = "WithOpponent", startsAt = DateTimeOffset.UtcNow.AddDays(2), teamSize };

        await AssertProblemAsync(await PostAsync(_playerToken, body), HttpStatusCode.BadRequest, "match.invalid_team_size");
    }

    private object ValidBody(int? venueId = null, DateTimeOffset? startsAt = null) => new
    {
        venueId = venueId ?? _venueId,
        type = "Mixed",
        startsAt = startsAt ?? DateTimeOffset.UtcNow.AddDays(2),
        teamSize = 7,
        externalPlayerCount = 2,
        description = "Kramponsuz gelmeyin.",
    };

    private Task<int> AddVenueAsync(bool active) => fixture.QueryAsync(async context =>
    {
        var venue = new Venue($"Saha {Guid.NewGuid():N}", "Moda Cd. 1", 40.98, 29.03, fixture.SeededDistrictId);
        if (!active)
        {
            venue.Deactivate();
        }

        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return venue.Id;
    });

    private Task<Match> LoadAsync(Guid id) => fixture.QueryAsync(context =>
        context.Matches.AsNoTracking().Include(m => m.Participations).Include(m => m.Guests).SingleAsync(m => m.Id == id));

    private async Task<(Guid UserId, string Token)> RegisterAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName = "Mert",
            lastName = "Kaya",
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private Task<HttpResponseMessage> PostAsync(string? token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(body) };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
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
