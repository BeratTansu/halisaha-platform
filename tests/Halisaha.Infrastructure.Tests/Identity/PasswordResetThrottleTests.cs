using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Persistence;

namespace Halisaha.Infrastructure.Tests.Identity;

public class PasswordResetThrottleTests
{
    private readonly SettableClock _clock = new(new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void OneMailAMinute_PerAddress()
    {
        var throttle = new PasswordResetThrottle(_clock);

        Assert.True(throttle.TryAcquire("MERT@X.TEST"));
        _clock.Now += TimeSpan.FromSeconds(59);
        Assert.False(throttle.TryAcquire("MERT@X.TEST"));
        Assert.True(throttle.TryAcquire("AHMET@X.TEST")); // başka adres etkilenmez
        _clock.Now += TimeSpan.FromSeconds(1);
        Assert.True(throttle.TryAcquire("MERT@X.TEST"));
    }

    [Fact]
    public void ARefusedRequest_DoesNotExtendTheWait() // reddedilen istek pencereyi yeniden başlatmaz
    {
        var throttle = new PasswordResetThrottle(_clock);
        throttle.TryAcquire("MERT@X.TEST");

        _clock.Now += TimeSpan.FromSeconds(30);
        Assert.False(throttle.TryAcquire("MERT@X.TEST"));
        _clock.Now += TimeSpan.FromSeconds(30);

        Assert.True(throttle.TryAcquire("MERT@X.TEST"));
    }

    [Fact]
    public async Task ManyAtOnce_OnlyOneGetsThrough()
    {
        var throttle = new PasswordResetThrottle(_clock);

        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => throttle.TryAcquire("MERT@X.TEST"))));

        Assert.Equal(1, results.Count(r => r));
    }
}
