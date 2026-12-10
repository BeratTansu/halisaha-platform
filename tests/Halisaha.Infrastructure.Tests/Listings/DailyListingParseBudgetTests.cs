using Halisaha.Infrastructure.Listings;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Tests.Listings;

/// <summary>Karar 19-3: bütün uygulamanın günlük ilan çözümleme tavanı; gün UTC'ye göre döner.</summary>
public class DailyListingParseBudgetTests
{
    private readonly MovableClock _clock = new(new DateTimeOffset(2026, 12, 10, 23, 0, 0, TimeSpan.Zero));

    [Fact]
    public void TheLimit_IsCounted_AndTheNextDayStartsAgain()
    {
        var budget = new DailyListingParseBudget(Options.Create(new ListingParsingOptions { DailyLimit = 2 }), _clock);

        Assert.True(budget.TryConsume());
        Assert.True(budget.TryConsume());
        Assert.False(budget.TryConsume());

        _clock.Now = _clock.Now.AddHours(1); // UTC gece yarısı
        Assert.True(budget.TryConsume());
    }

    [Fact]
    public void AZeroLimit_TurnsTheFeatureOff()
    {
        var budget = new DailyListingParseBudget(Options.Create(new ListingParsingOptions { DailyLimit = 0 }), _clock);

        Assert.False(budget.TryConsume());
    }

    [Fact]
    public void ParallelCalls_NeverExceedTheLimit()
    {
        var budget = new DailyListingParseBudget(Options.Create(new ListingParsingOptions { DailyLimit = 50 }), _clock);

        var granted = 0;
        Parallel.For(0, 500, _ =>
        {
            if (budget.TryConsume())
            {
                Interlocked.Increment(ref granted);
            }
        });

        Assert.Equal(50, granted);
    }

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
