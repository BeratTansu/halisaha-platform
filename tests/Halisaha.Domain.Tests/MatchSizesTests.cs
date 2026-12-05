using Halisaha.Domain.Common;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>"Kaça kaç?" → kapasite (Dilim 16). Berat'ın denemesi: rakipli maçta "14" yazınca 14 kişilik tek takım çıktı.</summary>
public sealed class MatchSizesTests
{
    [Theory]
    [InlineData(MatchType.Mixed, 7, 14)]        // iki takım da platformdan
    [InlineData(MatchType.WithOpponent, 7, 7)]  // rakip dışarıdan: yalnızca bizim takım
    [InlineData(MatchType.Mixed, 2, 4)]
    [InlineData(MatchType.WithOpponent, 11, 11)]
    public void Capacity_IsWhatThePlatformFills(MatchType type, int teamSize, int capacity)
    {
        Assert.Equal(capacity, MatchSizes.CapacityOf(type, teamSize));
        Assert.Equal(teamSize, MatchSizes.TeamSizeOf(type, capacity)); // gidiş-dönüş aynı
    }

    [Theory]
    [InlineData(1)]
    [InlineData(12)]
    public void ATeamSizeOutOfRange_Is400(int teamSize)
    {
        var exception = Assert.Throws<DomainException>(() => MatchSizes.CapacityOf(MatchType.WithOpponent, teamSize));

        Assert.Equal(("match.invalid_team_size", DomainErrorKind.Validation), (exception.Code, exception.Kind));
    }

    [Fact]
    public void TheMatch_KnowsItsTeamSize()
    {
        Assert.Equal(7, TestData.OpenMatch(capacity: 14).TeamSize);
        Assert.Equal(7, TestData.OpenMatch(capacity: 7, type: MatchType.WithOpponent).TeamSize);
    }

    [Fact]
    public void UpdateTeamSize_ChecksWhoBeforeTheSize_ThenSetsTheCapacity()
    {
        var match = TestData.OpenMatch(capacity: 7, externalPlayerCount: 0, type: MatchType.WithOpponent);

        var stranger = Assert.Throws<DomainException>(() => match.UpdateTeamSize(TestData.Mert, 99, 0, TestData.Now));
        Assert.Equal("match.not_organizer", stranger.Code); // 403 önce gelir

        match.UpdateTeamSize(TestData.Organizer, 6, 1, TestData.Now);
        Assert.Equal((6, 6, 4), (match.Capacity, match.TeamSize, match.MissingPlayers)); // 6 − (sen + 1)
    }
}
