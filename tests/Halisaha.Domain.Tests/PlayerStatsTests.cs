using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Özetin eşikleri ve yuvarlaması (Dilim 9; G3, G4; karar 3A). Sayılacak kayıtları sorgu seçer, burası özetler.</summary>
public class PlayerStatsTests
{
    private static readonly Attendance[] NoMatches = [];

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, 5.0)]
    [InlineData(2, 4.5)] // eşiğin bir altı: iki puanlı ortalama, puanı kimin verdiğini tahmin ettirir
    public void Rating_BelowThreeScores_IsHidden(int count, double? average)
    {
        Assert.Null(PlayerStats.Summarize(count, average, NoMatches).Rating);
    }

    [Theory]
    [InlineData(3, 4.0, 4.0)]
    [InlineData(3, 3.6666666, 3.7)]
    [InlineData(4, 4.25, 4.3)] // yarım yukarı: bankacı yuvarlaması 4,2 derdi
    [InlineData(50, 4.5, 4.5)]
    public void Rating_FromThreeScores_IsShown_RoundedToOneDecimal(int count, double average, double shown)
    {
        Assert.Equal(new RatingSummary(shown, count), PlayerStats.Summarize(count, average, NoMatches).Rating);
    }

    [Fact]
    public void Reliability_BelowThreeMatches_IsHidden_EvenWhenAllWereMissed()
    {
        Assert.Null(PlayerStats.Summarize(0, null, [Attendance.Absent, Attendance.Absent]).Reliability);
    }

    [Fact]
    public void Reliability_FromThreeMatches_CountsPresentOverTotal()
    {
        var summary = PlayerStats.Summarize(0, null, [Attendance.Present, Attendance.Absent, Attendance.Present]);

        Assert.Equal(new ReliabilitySummary(2, 3), summary.Reliability);
        Assert.Null(summary.Rating);
    }

    [Fact]
    public void Reliability_AtTheWindow_IsNineOfTen()
    {
        Attendance[] lastTen = [.. Enumerable.Repeat(Attendance.Present, 9), Attendance.Absent];

        Assert.Equal(new ReliabilitySummary(9, 10), PlayerStats.Summarize(0, null, lastTen).Reliability);
    }

    [Fact]
    public void MoreThanTheWindow_OrAnUnmarkedRecord_IsAProgrammingError()
    {
        // Pencereyi ve "işaretli" filtresini sorgu uygular; buraya fazlası gelirse sorgu bozulmuş demektir.
        Assert.Throws<ArgumentException>(() => PlayerStats.Summarize(0, null, [.. Enumerable.Repeat(Attendance.Present, MatchRules.ReliabilityWindow + 1)]));
        Assert.Throws<ArgumentException>(() => PlayerStats.Summarize(0, null, [Attendance.Present, Attendance.NotRecorded, Attendance.Present]));
    }
}
