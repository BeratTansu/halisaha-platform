using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Görünen durum (Dilim 7): saklanan karar saatten, saat kadrodan önce gelir. Sınırlar tik hassasiyetinde.
/// </summary>
public class MatchStateTests
{
    private static readonly DateTimeOffset Start = TestData.StartsAt;
    private static readonly DateTimeOffset ResultDeadline = Start + MatchRules.CompletionWindow;

    [Fact]
    public void Open_BeforeKickOff_WithFreeSpots_IsOpen()
        => Assert.Equal(MatchState.Open, MatchStates.Of(MatchStatus.Open, Start, missingPlayers: 3, Start - TestData.Tick));

    [Fact]
    public void Open_BeforeKickOff_WithNoFreeSpot_IsFull()
        => Assert.Equal(MatchState.Full, MatchStates.Of(MatchStatus.Open, Start, missingPlayers: 0, Start - TestData.Tick));

    [Fact]
    public void Open_AtKickOff_IsStarted_EvenWhenFull()
    {
        Assert.Equal(MatchState.Started, MatchStates.Of(MatchStatus.Open, Start, missingPlayers: 3, Start));
        Assert.Equal(MatchState.Started, MatchStates.Of(MatchStatus.Open, Start, missingPlayers: 0, Start));
    }

    [Fact]
    public void Open_UntilTheEndOfTheCompletionWindow_IsStarted_ThenWithoutResult()
    {
        Assert.Equal(MatchState.Started, MatchStates.Of(MatchStatus.Open, Start, 3, ResultDeadline));
        Assert.Equal(MatchState.WithoutResult, MatchStates.Of(MatchStatus.Open, Start, 3, ResultDeadline + TestData.Tick));
    }

    [Theory]
    [InlineData(-1)] // başlamadan önce iptal
    [InlineData(1)]  // saat geçse de
    [InlineData(30)] // sonuç süresi bitse de
    public void Cancelled_StaysCancelled_WhateverTheClockSays(int days)
        => Assert.Equal(MatchState.Cancelled, MatchStates.Of(MatchStatus.Cancelled, Start, 0, Start.AddDays(days)));

    [Fact]
    public void Completed_StaysCompleted_AfterTheWindow()
        => Assert.Equal(MatchState.Completed, MatchStates.Of(MatchStatus.Completed, Start, 3, ResultDeadline.AddDays(1)));

    [Fact]
    public void UnknownStatus_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => MatchStates.Of((MatchStatus)99, Start, 3, Start));

    [Fact]
    public void StateAt_UsesTheMatchsOwnFacts()
    {
        var match = TestData.OpenMatch(capacity: 2, externalPlayerCount: 1); // organizatör + 1 dış oyuncu = dolu

        Assert.Equal(MatchState.Full, match.StateAt(TestData.Now));
        Assert.Equal(MatchState.Started, match.StateAt(TestData.StartsAt));
    }
}
