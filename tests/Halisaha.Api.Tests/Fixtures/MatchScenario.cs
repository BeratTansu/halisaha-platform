using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Domain.Entities;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Maç sonrası testlerinin (tamamlama, yoklama, puan) ortak sahnesi: <see cref="TestClock"/>'lu ayrı bir host, aynı
/// veritabanı. Token'lar bu host'un kendi anahtarıyla alınır (her host kendi rastgele anahtarını üretir).
/// </summary>
public sealed class MatchScenario : IAsyncDisposable
{
    private readonly ApiFixture _fixture;
    private readonly WebApplicationFactory<Program> _factory;

    public MatchScenario(ApiFixture fixture, Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder>? configure = null)
    {
        _fixture = fixture;
        _factory = fixture.CreateFactory(builder =>
        {
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
            configure?.Invoke(builder);
        });
        Client = _factory.CreateClient();
    }

    public TestClock Clock { get; } = new();

    /// <summary>Bu host'un servisleri (Dilim 22: arka plan işlerinin handler'ını sahte saatle doğrudan çağırmak için).</summary>
    public IServiceProvider Services => _factory.Services;

    public HttpClient Client { get; }

    /// <summary>Dilim 33: WebSocket denemeleri ve elle üretilen token'lar için host'un kendisi.</summary>
    public WebApplicationFactory<Program> Factory => _factory;

    public async Task<(Guid UserId, string Token)> RegisterAsync(string firstName, string lastName)
    {
        var response = await Client.PostAsJsonAsync("/api/auth/register", new
        {
            email = $"{Guid.NewGuid():N}@test.local",
            password = "halisaha1",
            firstName,
            lastName,
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = _fixture.SeededDistrictId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return (json.RootElement.GetProperty("userId").GetGuid(), json.RootElement.GetProperty("accessToken").GetString()!);
    }

    /// <summary>Saate göre bir saat sonra başlayan maç; organizatör kadroda. <paramref name="teamSize"/> "kaça kaç" (7 = 7'ye 7).</summary>
    public async Task<Guid> CreateMatchAsync(string organizerToken, int teamSize = 7, int external = 0, string type = "Mixed")
    {
        var venueId = await _fixture.QueryAsync(async context =>
        {
            var venue = new Venue($"Saha {Guid.NewGuid():N}", "Moda Cd. 1", 40.98, 29.03, _fixture.SeededDistrictId);
            context.Venues.Add(venue);
            await context.SaveChangesAsync();
            return venue.Id;
        });
        var response = await SendAsync("POST", "/api/matches", organizerToken, new
        {
            venueId, type, startsAt = Clock.GetUtcNow().AddHours(1), teamSize, externalPlayerCount = external,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadJsonAsync(response);
        return json.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Dilim 17: +1'ler listeyle (<c>[{ name, position }]</c>). Cevap olduğu gibi döner (hata testleri için).</summary>
    public async Task<HttpResponseMessage> PostMatchWithGuestsAsync(string organizerToken, object guests, int teamSize = 7, string type = "Mixed")
    {
        var venueId = await _fixture.QueryAsync(async context =>
        {
            var venue = new Venue($"Saha {Guid.NewGuid():N}", "Moda Cd. 1", 40.98, 29.03, _fixture.SeededDistrictId);
            context.Venues.Add(venue);
            await context.SaveChangesAsync();
            return venue.Id;
        });
        return await SendAsync("POST", "/api/matches", organizerToken, new
        {
            venueId, type, startsAt = Clock.GetUtcNow().AddHours(1), teamSize, guests,
        });
    }

    /// <summary>Oyuncu başvurur, organizatör kabul eder: oyuncu kadroda.</summary>
    public async Task JoinAsync(Guid matchId, string organizerToken, string playerToken)
    {
        var applied = await SendAsync("POST", $"/api/matches/{matchId}/applications", playerToken);
        Assert.Equal(HttpStatusCode.Created, applied.StatusCode);
        using var json = await ReadJsonAsync(applied);
        var requestId = json.RootElement.GetProperty("id").GetGuid();
        var accepted = await SendAsync("POST", $"/api/matches/{matchId}/requests/{requestId}/accept", organizerToken);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);

        // Saat kendiliğinden ilerlemez: ilerletilmezse herkes aynı anda katılır ve kadro sırası JoinedAt eşitliğinde
        // rastgele Guid'e kalır (Dilim 8 kalıbı: rastgele veriyi elle yazılmış sırayla karşılaştırma).
        Clock.Advance(TimeSpan.FromSeconds(1));
    }

    public Task<HttpResponseMessage> SendAsync(string method, string url, string? token, object? body = null)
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

        return Client.SendAsync(request);
    }

    public Task<T> QueryAsync<T>(Func<Halisaha.Infrastructure.Persistence.HalisahaDbContext, Task<T>> query) => _fixture.QueryAsync(query);

    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    public static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await ReadJsonAsync(response);
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        return json;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
    }
}
