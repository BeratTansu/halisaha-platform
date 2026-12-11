using Halisaha.Application.Commands.Notifications;
using Halisaha.Application.Queries.Notifications;
using Halisaha.Application.Tests.Fakes;

namespace Halisaha.Application.Tests.Queries.Notifications;

/// <summary>Dilim 21: liste ve sayı son 30 günle, liste 50 ile sınırlı; "okudum" geleceği okumuş saymaz.</summary>
public class NotificationHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mert = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly FakeNotificationStore _store = new();
    private readonly FixedTimeProvider _clock = new(Now);

    [Fact]
    public async Task List_AsksForTheLast30Days_AtMost50()
    {
        await new ListNotificationsHandler(_store, _clock).HandleAsync(new ListNotificationsQuery(Mert), CancellationToken.None);

        Assert.Equal((Mert, Now.AddDays(-30), 50), _store.Listed);
    }

    [Fact]
    public async Task Count_UsesTheSame30DayWindowAsTheList()
    {
        _store.Unread = 4;

        var count = await new CountUnreadNotificationsHandler(_store, _clock).HandleAsync(new CountUnreadNotificationsQuery(Mert), CancellationToken.None);

        Assert.Equal(4, count);
        Assert.Equal((Mert, Now.AddDays(-30)), _store.Counted);
    }

    [Fact]
    public async Task MarkRead_WithAPastTime_ReadsUpToThatTime_StampedNow()
    {
        var seen = Now.AddMinutes(-3);

        await new MarkNotificationsReadHandler(_store, _clock).HandleAsync(new MarkNotificationsReadCommand(Mert, seen), CancellationToken.None);

        Assert.Equal((Mert, seen, Now), _store.Marked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)] // bir tık sonrası
    [InlineData(525_600)] // bir yıl sonrası (dakika)
    public async Task MarkRead_WithoutATime_OrAFutureOne_ReadsUpToNow(int? minutesAhead)
    {
        DateTimeOffset? upTo = minutesAhead is { } m ? Now.AddMinutes(m) : null;

        await new MarkNotificationsReadHandler(_store, _clock).HandleAsync(new MarkNotificationsReadCommand(Mert, upTo), CancellationToken.None);

        Assert.Equal((Mert, Now, Now), _store.Marked);
    }

    [Fact]
    public async Task CleanUp_DeletesWhatTheListNoLongerShows()
    {
        var deleted = await new CleanUpNotificationsHandler(_store, _clock).HandleAsync(CancellationToken.None);

        Assert.Equal((3, Now.AddDays(-30)), (deleted, _store.Cutoff));
    }

    [Fact]
    public async Task WithoutAnActor_ItIsAProgrammingError()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => new ListNotificationsHandler(_store, _clock).HandleAsync(new ListNotificationsQuery(Guid.Empty), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => new MarkNotificationsReadHandler(_store, _clock).HandleAsync(new MarkNotificationsReadCommand(Guid.Empty, null), CancellationToken.None));
    }
}
