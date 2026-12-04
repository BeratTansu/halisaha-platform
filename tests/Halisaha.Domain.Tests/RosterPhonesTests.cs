using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>G2 (Dilim 14): the phone window and the three conditions. The roster SQL is bound to the same edges in the API tests.</summary>
public class RosterPhonesTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(-48 * 60 * 60)] // two days before: Mert can call Ahmet to ask about the pitch
    [InlineData(0)] // kick-off
    [InlineData(3 * 60 * 60 - 1)] // one second before the limit
    public void OpenMatch_BeforeTheLimit_IsOpen(int secondsFromStart) =>
        Assert.True(RosterPhones.IsWindowOpen(MatchStatus.Open, Start, Start.AddSeconds(secondsFromStart)));

    [Theory]
    [InlineData(3 * 60 * 60)] // exactly at the limit
    [InlineData(3 * 60 * 60 + 1)]
    [InlineData(6 * 24 * 60 * 60)] // still within the completion window, but long after the game
    public void OpenMatch_FromTheLimitOn_IsClosed(int secondsFromStart) =>
        Assert.False(RosterPhones.IsWindowOpen(MatchStatus.Open, Start, Start.AddSeconds(secondsFromStart)));

    [Theory]
    [InlineData(MatchStatus.Cancelled)]
    [InlineData(MatchStatus.Completed)]
    public void CancelledOrCompleted_IsClosed_EvenBeforeTheStart(MatchStatus status) =>
        Assert.False(RosterPhones.IsWindowOpen(status, Start, Start.AddHours(-1)));

    [Fact]
    public void VisibleAfterStart_IsThreeHours() => Assert.Equal(TimeSpan.FromHours(3), RosterPhones.VisibleAfterStart);

    [Theory]
    [InlineData(true, true, true, "0532 418 27 17")]
    [InlineData(false, true, true, null)] // Can applied but is not on the roster
    [InlineData(true, false, true, null)] // the window has closed
    [InlineData(true, true, false, null)] // Emre keeps his number to himself
    public void Show_NeedsAllThree(bool viewerOnRoster, bool windowOpen, bool ownerShows, string? expected) =>
        Assert.Equal(expected, RosterPhones.Show(viewerOnRoster, windowOpen, ownerShows, "0532 418 27 17"));

    [Fact]
    public void Show_OptedInWithoutANumber_IsNull() => Assert.Null(RosterPhones.Show(true, true, true, null));
}
