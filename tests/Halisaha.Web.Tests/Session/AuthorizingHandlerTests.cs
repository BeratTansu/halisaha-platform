using System.Net;
using System.Net.Http.Json;
using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.Session;

/// <summary>
/// Uygulamanın API istemcisi (Dilim 12): token ekleme, 401'de bir kez yenileme ve tekrar gönderme, kimlik
/// endpoint'lerinde yenilememe, aynı anda gelen 401'lerin tek yenilemeyi paylaşması. Tarayıcıdaki sekmeler arası kilit
/// (session.js) burada sahte koordinatörle temsil edilir; o kısım tarayıcıda elle denenir.
/// </summary>
public sealed class AuthorizingHandlerTests
{
    private static readonly AuthResponse Fresh = new(Guid.Parse("3a5c7e9b-2d4f-4b6a-8c1e-5f7a9b0c2d4e"), "fresh-token", 900);

    private readonly AccessTokenStore _tokens = new();
    private readonly FakeCoordinator _coordinator = new();
    private readonly RecordingHandler _api = new();
    private readonly SessionRefresher _refresher;
    private readonly HttpClient _client;

    public AuthorizingHandlerTests()
    {
        _refresher = new SessionRefresher(_coordinator, _tokens);
        _client = new HttpClient(new AuthorizingHandler(_tokens, _refresher) { InnerHandler = _api })
        {
            BaseAddress = new Uri("https://halisaha.test/"),
        };
    }

    [Fact]
    public async Task SignedIn_TheAccessTokenGoesAsBearer()
    {
        _tokens.Set(new AuthResponse(Fresh.UserId, "current-token", 900));

        await _client.GetAsync("api/me");

        Assert.Equal("Bearer current-token", Assert.Single(_api.Authorizations));
    }

    [Fact]
    public async Task SignedOut_NoAuthorizationHeader()
    {
        await _client.GetAsync("api/locations/provinces");

        Assert.Null(Assert.Single(_api.Authorizations));
    }

    [Fact]
    public async Task On401_RefreshesOnce_AndResendsTheSameRequestWithTheNewToken()
    {
        _tokens.Set(new AuthResponse(Fresh.UserId, "expired-token", 900));
        _api.Respond(HttpStatusCode.Unauthorized, HttpStatusCode.Created);
        _coordinator.Result = (RefreshOutcome.Refreshed, Fresh);

        var response = await _client.PostAsJsonAsync("api/matches/1/applications", new { note = "geliyorum" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1, _coordinator.Calls);
        Assert.Equal(["Bearer expired-token", "Bearer fresh-token"], _api.Authorizations);
        Assert.Equal(["{\"note\":\"geliyorum\"}", "{\"note\":\"geliyorum\"}"], _api.Bodies); // gövde ikinci kez de gider
        Assert.Equal("fresh-token", _tokens.AccessToken);
    }

    [Fact]
    public async Task AfterAPageReload_NoTokenYet_The401AlsoTriesTheCookie()
    {
        // Sayfa yenilendi: bellek boş, çerez duruyor. İlk 401 yenilemeyi tetikler.
        _api.Respond(HttpStatusCode.Unauthorized, HttpStatusCode.OK);
        _coordinator.Result = (RefreshOutcome.Refreshed, Fresh);

        var response = await _client.GetAsync("api/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([null, "Bearer fresh-token"], _api.Authorizations);
    }

    [Fact]
    public async Task RefreshRejected_The401Stays_TheTokenIsDropped_AndTheSessionEnds()
    {
        _tokens.Set(new AuthResponse(Fresh.UserId, "expired-token", 900));
        _api.Respond(HttpStatusCode.Unauthorized);
        _coordinator.Result = (RefreshOutcome.Rejected, null);
        var ended = 0;
        _refresher.SessionEnded += () => ended++;

        var response = await _client.GetAsync("api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Single(_api.Authorizations); // tekrar gönderilmedi
        Assert.False(_tokens.IsSignedIn);
        Assert.Equal(1, ended);
    }

    [Fact]
    public async Task RefreshRejected_WhileNeverSignedIn_IsNotASessionEnd()
    {
        // Çerezi olmayan ziyaretçi: "oturumun sona erdi" demek yanlış olur, zaten giriş yapmamıştı.
        _api.Respond(HttpStatusCode.Unauthorized);
        _coordinator.Result = (RefreshOutcome.Rejected, null);
        var ended = 0;
        _refresher.SessionEnded += () => ended++;

        await _client.GetAsync("api/me");

        Assert.Equal(0, ended);
    }

    [Fact]
    public async Task ApiUnreachable_KeepsTheSession()
    {
        // Sahada çekim koptu: yenileme isteği gidemedi. Ahmet'in oturumu kapanmaz.
        _tokens.Set(new AuthResponse(Fresh.UserId, "expired-token", 900));
        _api.Respond(HttpStatusCode.Unauthorized);
        _coordinator.Result = (RefreshOutcome.Unavailable, null);
        var ended = 0;
        _refresher.SessionEnded += () => ended++;

        var response = await _client.GetAsync("api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("expired-token", _tokens.AccessToken);
        Assert.Equal(0, ended);
    }

    [Fact]
    public async Task A401AfterTheRetry_IsReturned_WithoutASecondRefresh()
    {
        _tokens.Set(new AuthResponse(Fresh.UserId, "expired-token", 900));
        _api.Respond(HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized);
        _coordinator.Result = (RefreshOutcome.Refreshed, Fresh);

        var response = await _client.GetAsync("api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(1, _coordinator.Calls); // döngü yok
        Assert.Equal(2, _api.Authorizations.Count);
    }

    [Theory]
    [InlineData("api/auth/login")]
    [InlineData("api/auth/register")]
    [InlineData("api/auth/refresh")]
    [InlineData("api/auth/logout")]
    public async Task AuthEndpoints_AreNeverRefreshed(string url)
    {
        // Login'deki 401 "parola yanlış", refresh'teki 401 "oturum bitti": yenilemek bir şey çözmez.
        _tokens.Set(new AuthResponse(Fresh.UserId, "expired-token", 900));
        _api.Respond(HttpStatusCode.Unauthorized);
        _coordinator.Result = (RefreshOutcome.Refreshed, Fresh);

        var response = await _client.PostAsync(url, content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, _coordinator.Calls);
        Assert.Single(_api.Authorizations);
    }

    [Fact]
    public async Task FiveConcurrent401s_ShareOneRefresh()
    {
        // Ekran açılırken beş istek birden 401 alır. Beş ayrı yenileme aynı çerezi beş kez gönderir; sunucu dördünü
        // tekrar kullanım sayıp oturumu düşürürdü. Hepsi aynı yenilemeyi bekler.
        _tokens.Set(new AuthResponse(Fresh.UserId, "expired-token", 900));
        _api.RespondByToken = token => token == "Bearer fresh-token" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized;
        _coordinator.Result = (RefreshOutcome.Refreshed, Fresh);
        _coordinator.Gate = new TaskCompletionSource();

        var requests = Enumerable.Range(0, 5).Select(_ => _client.GetAsync("api/me")).ToList();
        await _api.WaitForRequestsAsync(5);
        _coordinator.Gate.SetResult();
        var responses = await Task.WhenAll(requests);

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, _coordinator.Calls);
    }

    private sealed class FakeCoordinator : IRefreshCoordinator
    {
        private int _calls;

        public int Calls => _calls;

        public (RefreshOutcome Outcome, AuthResponse? Response) Result { get; set; } = (RefreshOutcome.Rejected, null);

        public TaskCompletionSource? Gate { get; set; }

        public async Task<(RefreshOutcome Outcome, AuthResponse? Response)> RefreshAsync()
        {
            Interlocked.Increment(ref _calls);
            if (Gate is not null)
            {
                await Gate.Task;
            }

            return Result;
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _queue = new();
        private readonly object _gate = new();
        private int _count;

        public List<string?> Authorizations { get; } = [];

        public List<string> Bodies { get; } = [];

        public Func<string?, HttpStatusCode>? RespondByToken { get; set; }

        public void Respond(params HttpStatusCode[] statuses)
        {
            foreach (var status in statuses)
            {
                _queue.Enqueue(status);
            }
        }

        public async Task WaitForRequestsAsync(int count)
        {
            while (Volatile.Read(ref _count) < count)
            {
                await Task.Delay(10);
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var authorization = request.Headers.Authorization?.ToString();
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            HttpStatusCode status;
            lock (_gate)
            {
                Authorizations.Add(authorization);
                if (body is not null)
                {
                    Bodies.Add(body);
                }

                status = RespondByToken?.Invoke(authorization) ?? (_queue.Count > 0 ? _queue.Dequeue() : HttpStatusCode.OK);
            }

            Interlocked.Increment(ref _count);
            return new HttpResponseMessage(status);
        }
    }
}
