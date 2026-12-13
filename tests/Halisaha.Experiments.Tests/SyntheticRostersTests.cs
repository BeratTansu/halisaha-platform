using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Experiments.Tests;

public sealed class SyntheticRostersTests
{
    [Fact]
    public void TheSameSeed_GivesTheSameRoster()
    {
        var first = SyntheticRosters.Create(7, RosterSpec.Full(7));
        var second = SyntheticRosters.Create(7, RosterSpec.Full(7));

        Assert.Equal(first.Players, second.Players, PlayerComparer.Instance);
        Assert.Equal(first.Teammates, second.Teammates);
        Assert.NotEqual(first.Players[0].Id, SyntheticRosters.Create(8, RosterSpec.Full(7)).Players[0].Id);
    }

    [Theory]
    [InlineData(5, 10, 2, 0)]
    [InlineData(7, 14, 0, 0)]
    [InlineData(7, 13, 3, 2)]
    [InlineData(11, 22, 2, 2)]
    public void TheRoster_FollowsTheSpec(int teamSize, int players, int keepers, int fixedGuests)
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var problem = SyntheticRosters.Create(seed, new RosterSpec(teamSize, players, keepers, fixedGuests));

            Assert.Equal(teamSize, problem.TeamSize);
            Assert.Equal(players, problem.Players.Count);
            Assert.Equal(players, problem.Players.Select(p => p.Id).Distinct().Count());
            Assert.Equal(keepers, problem.Players.Count(p => p.Primary == Position.Goalkeeper));
            Assert.Equal(fixedGuests, problem.Players.Count(p => p.IsGuest && p.FixedTeam is not null && p.Primary is null));
            Assert.All(problem.Players, p =>
            {
                Assert.InRange(p.Strength, MatchRules.MinSkillLevel, MatchRules.MaxSkillLevel);
                for (var a = 0; a < 5; a++)
                {
                    Assert.InRange(p.Attributes[a], 1, 5);
                }
            });
            Assert.All(problem.Teammates, t =>
            {
                Assert.NotEqual(t.First, t.Second);
                Assert.InRange(t.Count, 1, 5);
                Assert.DoesNotContain(problem.Players.Where(p => p.IsGuest), g => g.Id == t.First || g.Id == t.Second);
            });
            _ = CompiledProblem.Of(problem); // ürünün kurallarına uyuyor
        }
    }

    [Fact]
    public void Positions_AreSpreadOverTheLines()
    {
        var players = Enumerable.Range(0, 200).SelectMany(seed => SyntheticRosters.Create(seed, RosterSpec.Full(7)).Players)
            .Where(p => p.Primary != Position.Goalkeeper).ToList();

        foreach (var line in new[] { Position.Defender, Position.Midfielder, Position.Forward })
        {
            Assert.InRange(players.Count(p => p.Primary == line) / (double)players.Count, 0.25, 0.42);
        }

        // Forvetin şutu defansçınınkinden yüksek (pozisyon profili).
        var forwards = players.Where(p => p.Primary == Position.Forward).Average(p => p.Attributes.Shooting - p.Strength);
        var defenders = players.Where(p => p.Primary == Position.Defender).Average(p => p.Attributes.Shooting - p.Strength);
        Assert.True(forwards > defenders + 0.8, $"{forwards} / {defenders}");
    }

    [Fact]
    public void Normal_HasTheRequestedMeanAndDeviation()
    {
        var random = new Random(1);
        var values = Enumerable.Range(0, 20000).Select(_ => SyntheticRosters.Normal(random, 3, 1)).ToList();
        var mean = values.Average();
        var deviation = Math.Sqrt(values.Average(v => (v - mean) * (v - mean)));

        Assert.InRange(mean, 2.97, 3.03);
        Assert.InRange(deviation, 0.97, 1.03);
    }

    [Fact]
    public void ImpossibleSpecs_AreRejected()
    {
        Assert.Throws<ArgumentException>(() => SyntheticRosters.Create(1, new RosterSpec(5, 11)));
        Assert.Throws<ArgumentException>(() => SyntheticRosters.Create(1, new RosterSpec(5, 4, Keepers: 3, FixedGuests: 2)));
    }

    private sealed class PlayerComparer : IEqualityComparer<BalancePlayer>
    {
        public static readonly PlayerComparer Instance = new();

        public bool Equals(BalancePlayer? x, BalancePlayer? y) =>
            x is not null && y is not null && x.Id == y.Id && x.Primary == y.Primary && x.Secondary == y.Secondary && x.Side == y.Side
            && x.Strength.Equals(y.Strength) && x.Attributes == y.Attributes && x.RecentSpots.SequenceEqual(y.RecentSpots)
            && x.CurrentTeam == y.CurrentTeam && x.FixedTeam == y.FixedTeam;

        public int GetHashCode(BalancePlayer obj) => obj.Id.GetHashCode();
    }
}
