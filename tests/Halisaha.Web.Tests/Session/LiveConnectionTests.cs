using Halisaha.Web.Session;
using Halisaha.Web.Tests.TestDoubles;

namespace Halisaha.Web.Tests.Session;

/// <summary>Bağlantının ayakta kalması (Dilim 33): sahte ağ ve beklemeyen saatle.</summary>
public sealed class LiveConnectionTests
{
    private readonly InstantClock _clock = new();
    private readonly FakeTransport _transport = new();
    private readonly FakeCoordinator _coordinator = new();
    private readonly AccessTokenStore _tokens;
    private readonly LiveConnection _live;

    public LiveConnectionTests()
    {
        _tokens = new AccessTokenStore(_clock);
        _live = new LiveConnection(_transport, _tokens, new SessionRefresher(_coordinator, _tokens), _clock);
    }

    private static AuthResponse Token(string value) => new(Guid.NewGuid(), value, 900);

    [Fact]
    public void WithoutASession_ItDoesNotConnect()
    {
        _live.Start();

        Assert.Empty(_transport.Attempts);
    }

    [Fact]
    public void Starting_Twice_OpensOneConnection_AndSignalsArrive()
    {
        _tokens.Set(Token("t1"));
        var opened = 0;
        ChatSignal? heard = null;
        _live.Opened += () => opened++;
        _live.ChatChanged += s => heard = s;

        _live.Start();
        _live.Start();
        _transport.Last.Open();
        _transport.Last.Send(new ChatSignal(ChatChange.Message, Guid.NewGuid(), null, null));

        Assert.Equal(["t1"], _transport.Attempts.Select(a => a.Token));
        Assert.Equal((1, true), (opened, _live.IsOpen));
        Assert.NotNull(heard);
    }

    [Fact]
    public async Task ADroppedConnection_IsOpenedAgain()
    {
        _tokens.Set(Token("t1"));
        _live.Start();
        _transport.Last.Open();

        _transport.Last.Close();
        await Eventually(() => _transport.Attempts.Count == 2);

        Assert.False(_live.IsOpen);
        _transport.Last.Open();
        Assert.True(_live.IsOpen);
    }

    /// <summary>Sunucu bağlantıyı token bitince kapatır; aynı token'la dönmek 401 olurdu.</summary>
    [Fact]
    public async Task AnExpiringToken_IsRefreshedBeforeConnecting()
    {
        _tokens.Set(Token("t1"));
        _live.Start();
        _transport.Last.Open();
        _coordinator.Result = (RefreshOutcome.Refreshed, Token("t2"));

        _clock.Now += TimeSpan.FromMinutes(15);
        _transport.Last.Close();
        await Eventually(() => _transport.Attempts.Count == 2);

        Assert.Equal(["t1", "t2"], _transport.Attempts.Select(a => a.Token));
    }

    [Fact]
    public async Task WhenTheSessionIsOver_ItStops()
    {
        _tokens.Set(Token("t1"));
        _live.Start();
        _transport.Last.Open();
        _coordinator.Result = (RefreshOutcome.Rejected, null);

        _clock.Now += TimeSpan.FromMinutes(15);
        _transport.Last.Close();
        await Eventually(() => !_tokens.IsSignedIn);
        await Task.Delay(50);

        Assert.Single(_transport.Attempts);
    }

    [Fact]
    public async Task SigningOut_ClosesIt_AndTheNextSessionOpensItsOwn()
    {
        _tokens.Set(Token("ahmet"));
        _live.Start();
        _transport.Last.Open();

        _tokens.Clear();
        await Eventually(() => !_live.IsOpen);
        await Task.Delay(50);
        Assert.Single(_transport.Attempts);

        _tokens.Set(Token("mert"));
        _live.Start();
        Assert.Equal(["ahmet", "mert"], _transport.Attempts.Select(a => a.Token));
    }

    /// <summary>Kapalı sunucuya saniyede bir gidilmez; sağlam bir bağlantıdan sonra yine çabuk denenir.</summary>
    [Fact]
    public async Task Failures_WaitLongerEachTime_AndAHealthyConnectionStartsOver()
    {
        _tokens.Set(Token("t1"));
        _transport.FailNext = 6;
        _live.Start();
        await Eventually(() => _transport.Attempts.Count == 7);

        _transport.Last.Open();
        _clock.Now += TimeSpan.FromSeconds(31);
        _transport.Last.Close();
        await Eventually(() => _transport.Attempts.Count == 8);

        Assert.Equal([1, 2, 5, 10, 30, 30, 1], _clock.Waits.Select(w => (int)w.TotalSeconds));
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    /// <summary>Beklemeler hemen biter, süreleri not edilir.</summary>
    private sealed class InstantClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

        public List<TimeSpan> Waits { get; } = [];

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Waits.Add(dueTime);
            return System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), period);
        }
    }

    private sealed class FakeTransport : ILiveTransport
    {
        public List<Attempt> Attempts { get; } = [];

        public Attempt Last => Attempts[^1];

        public int FailNext { get; set; }

        public Task RunAsync(string token, Action opened, Action<ChatSignal> received, CancellationToken cancellationToken)
        {
            var attempt = new Attempt(token, opened, received);
            Attempts.Add(attempt);
            return FailNext-- > 0 ? throw new HttpRequestException("offline") : attempt.Done.WaitAsync(cancellationToken);
        }
    }

    private sealed class Attempt(string token, Action opened, Action<ChatSignal> received)
    {
        private readonly TaskCompletionSource _closed = new();

        public string Token => token;

        public Task Done => _closed.Task;

        public void Open() => opened();

        public void Send(ChatSignal signal) => received(signal);

        public void Close() => _closed.SetResult();
    }
}
