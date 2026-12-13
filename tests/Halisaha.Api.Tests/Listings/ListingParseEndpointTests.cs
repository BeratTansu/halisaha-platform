using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Abstractions.Listings;
using Halisaha.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Listings;

/// <summary>
/// Dilim 19 uçtan uca: <c>POST /api/matches/parse-listing</c>. Model sahte (karar 19-11), geri kalan her şey gerçek: maskeleme,
/// sahanın veritabanından eşleşmesi, kurallar, cevap biçimi. Erişim politikası: giriş + profil, IP limiti, hiçbir şey yazmaz.
/// Anahtar verilmemiş uygulama (varsayılan) 503 döner ve açılmaya devam eder.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ListingParseEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Url = "/api/matches/parse-listing";

    private readonly StubParser _parser = new();
    private readonly TestClock _clock = new();
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = fixture.CreateFactory(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            services.AddScoped<IListingParser>(_ => _parser);
        }));
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task AListing_FillsTheForm_FromOurVenues_AndTheModelSeesNoPersonalData()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (venueId, venueName) = await AddVenueAsync($"Moda Arena {suffix}");
        var (_, token) = await RegisterAsync(_client);
        var tomorrow = Tomorrow();
        var text = $"Yarın 21:00 {venueName}'da 7'ye 7 karma, 3 kişi eksik. Ahmet Yılmaz 0532 123 45 67";
        _parser.Result = new ListingExtraction(
            Date: new ExtractedValue(tomorrow, "Yarın"),
            Time: new ExtractedValue("21:00", "21:00"),
            Venue: new ExtractedValue(venueName, $"{venueName}'da"),
            Type: new ExtractedValue("mixed", "karma"),
            TeamSize: new ExtractedValue("7", "7'ye 7"),
            MissingCount: new ExtractedValue("3", "3 kişi eksik"));

        var response = await PostAsync(_client, token, new { text });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal(["date", "description", "guests", "teamSize", "time", "type", "unmatchedVenue", "venue"], root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("unmatchedVenue").ValueKind);
        Assert.Equal($"Yarın 21:00 {venueName}'da 7'ye 7 karma, 3 kişi eksik. Ahmet Yılmaz", root.GetProperty("description").GetString());
        var venue = root.GetProperty("venue");
        Assert.Equal((venueId, venueName, fixture.SeededDistrictId), (venue.GetProperty("id").GetInt32(), venue.GetProperty("name").GetString(), venue.GetProperty("districtId").GetInt32()));
        Assert.True(venue.GetProperty("provinceId").GetInt32() > 0);
        Assert.Equal($"{venueName}'da", venue.GetProperty("evidence").GetString());
        Assert.Equal((tomorrow, "Yarın"), Value(root, "date"));
        Assert.Equal(("21:00", "21:00"), Value(root, "time"));
        Assert.Equal(("Mixed", "karma"), Value(root, "type"));
        Assert.Equal(7, root.GetProperty("teamSize").GetProperty("value").GetInt32());
        var guests = root.GetProperty("guests");
        Assert.Equal((10, 3, "3 kişi eksik"), (guests.GetProperty("count").GetInt32(), guests.GetProperty("missing").GetInt32(), guests.GetProperty("evidence").GetString()));

        var sent = _parser.Received!.MaskedText;
        Assert.DoesNotContain("Ahmet", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("Yılmaz", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("0532", sent, StringComparison.Ordinal);
        Assert.Contains(venueName, sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FieldsThatAreNotFound_AreNull_AndNothingIsWritten()
    {
        var (_, token) = await RegisterAsync(_client);
        var before = await fixture.QueryAsync(context => context.Set<Match>().CountAsync());
        _parser.Result = new ListingExtraction(Time: new ExtractedValue("21:00", "uydurma"));

        var response = await PostAsync(_client, token, new { text = "akşam maç var gelen?" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.All(json.RootElement.EnumerateObject().Where(p => p.Name != "description"), p => Assert.Equal(JsonValueKind.Null, p.Value.ValueKind));
        Assert.Equal("akşam maç var gelen?", json.RootElement.GetProperty("description").GetString());
        Assert.Equal(before, await fixture.QueryAsync(context => context.Set<Match>().CountAsync()));
    }

    [Fact]
    public async Task AnEmptyOrTooLongText_Is400()
    {
        var (_, token) = await RegisterAsync(_client);

        foreach (var body in new object[] { new { text = "  " }, new { }, new { text = new string('a', 501) } })
        {
            using var json = await MatchScenario.AssertProblemAsync(await PostAsync(_client, token, body), HttpStatusCode.BadRequest, "validation.failed");
            Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("text", out _));
        }

        Assert.Equal(0, _parser.Calls);
    }

    [Fact]
    public async Task Anonymous401_WithoutAProfile403()
    {
        await MatchScenario.AssertProblemAsync(await PostAsync(_client, token: null, new { text = "maç" }), HttpStatusCode.Unauthorized, "auth.unauthenticated");

        var (userId, token) = await RegisterAsync(_client);
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == userId).ExecuteDeleteAsync());
        await MatchScenario.AssertProblemAsync(await PostAsync(_client, token, new { text = "maç" }), HttpStatusCode.Forbidden, "match.player_profile_required");
        Assert.Equal(0, _parser.Calls);
    }

    [Fact]
    public async Task WithoutAKey_ItIs503_AndTheRestOfTheAppWorks()
    {
        // Gerçek kayıtlar: Testing ortamında anahtar yok → model kapalı.
        using var client = fixture.Factory.CreateClient();
        var (_, token) = await RegisterAsync(client);

        var response = await PostAsync(client, token, new { text = "Yarın 21:00 7'ye 7" });

        await MatchScenario.AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "ai.unavailable");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/me", token)).StatusCode);
    }

    [Fact]
    public async Task WhenTheModelFails_ItIs503()
    {
        var (_, token) = await RegisterAsync(_client);
        _parser.Unavailable = true;

        await MatchScenario.AssertProblemAsync(await PostAsync(_client, token, new { text = "maç" }), HttpStatusCode.ServiceUnavailable, "ai.unavailable");
    }

    [Fact]
    public async Task TheDailyLimit_Is503_WithoutCallingTheModel()
    {
        await using var factory = fixture.CreateFactory(builder =>
        {
            builder.UseSetting("Ai:DailyLimit", "1");
            builder.ConfigureTestServices(services => services.AddScoped<IListingParser>(_ => _parser));
        });
        using var client = factory.CreateClient();
        var (_, token) = await RegisterAsync(client);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, token, new { text = "maç" })).StatusCode);
        await MatchScenario.AssertProblemAsync(await PostAsync(client, token, new { text = "maç" }), HttpStatusCode.ServiceUnavailable, "ai.unavailable");
        Assert.Equal(1, _parser.Calls);
    }

    [Fact]
    public async Task TheThirdParseInAMinute_Is429_AndCreatingAMatchStillWorks()
    {
        await using var factory = fixture.CreateFactory(builder =>
        {
            builder.UseSetting("RateLimiting:ListingParse:PermitLimit", "2");
            builder.ConfigureTestServices(services => services.AddScoped<IListingParser>(_ => _parser));
        });
        using var client = factory.CreateClient();
        var (_, token) = await RegisterAsync(client);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, token, new { text = "maç" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, token, new { text = "maç" })).StatusCode);
        var third = await PostAsync(client, token, new { text = "maç" });

        await MatchScenario.AssertProblemAsync(third, HttpStatusCode.TooManyRequests, "system.rate_limited");
        Assert.True(third.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        Assert.Equal(2, _parser.Calls);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, HttpMethod.Get, "/api/me", token)).StatusCode);
    }

    private static (string, string) Value(JsonElement root, string name) =>
        (root.GetProperty(name).GetProperty("value").GetString()!, root.GetProperty(name).GetProperty("evidence").GetString()!);

    private string Tomorrow()
    {
        var istanbul = TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul"));
        return DateOnly.FromDateTime(istanbul.DateTime).AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private Task<(int Id, string Name)> AddVenueAsync(string name) => fixture.QueryAsync(async context =>
    {
        var venue = new Venue(name, "Moda Cd. 1", 40.98, 29.03, fixture.SeededDistrictId);
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return (venue.Id, name);
    });

    private async Task<(Guid UserId, string Token)> RegisterAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName = "Ahmet",
            lastName = "Yılmaz",
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string? token, object body) =>
        SendAsync(client, HttpMethod.Post, Url, token, body);

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return client.SendAsync(request);
    }

    private sealed class StubParser : IListingParser
    {
        public ListingExtraction Result { get; set; } = new();

        public bool Unavailable { get; set; }

        public ListingParseInput? Received { get; private set; }

        public int Calls { get; private set; }

        public Task<ListingExtraction> ParseAsync(ListingParseInput input, CancellationToken cancellationToken)
        {
            Calls++;
            Received = input;
            return Unavailable ? throw new ListingParserUnavailableException("test") : Task.FromResult(Result);
        }
    }
}
