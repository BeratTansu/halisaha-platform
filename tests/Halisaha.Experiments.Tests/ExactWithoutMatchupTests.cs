using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Experiments.Tests;

public sealed class ExactWithoutMatchupTests
{
    private static readonly double[] NoMatchup = [5, 4, 0, 2, 1];

    [Theory]
    [InlineData(3, 0)]
    [InlineData(3, 1)]
    [InlineData(3, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 0)]
    [InlineData(4, 1)]
    [InlineData(4, 2)]
    [InlineData(4, 4)]
    public void EqualsTheExhaustiveSearch(int teamSize, int keepers)
    {
        for (var seed = 0; seed < 3; seed++)
        {
            var problem = SyntheticRosters.Create(500 + (10 * keepers) + seed, RosterSpec.Full(teamSize, keepers));

            Assert.Equal(ExhaustiveSearch.Optimum(problem, NoMatchup), ExactWithoutMatchup.Optimum(problem, NoMatchup), precision: 9);
        }
    }

    [Fact]
    public void OtherWeightsWithoutMatchup_AlsoMatch()
    {
        double[] weights = [1, 1, 0, 3, 2];
        var problem = SyntheticRosters.Create(77, RosterSpec.Full(4, 2));

        Assert.Equal(ExhaustiveSearch.Optimum(problem, weights), ExactWithoutMatchup.Optimum(problem, weights), precision: 9);
    }

    [Fact]
    public void FieldSlots_FollowTheProductOrder_AndMirrorTeamB()
    {
        var formation = new Formation(3, 2, 1);

        var a = ExactWithoutMatchup.FieldSlots(Team.A, formation);
        var b = ExactWithoutMatchup.FieldSlots(Team.B, formation);

        Assert.Equal([Position.Defender, Position.Defender, Position.Defender, Position.Midfielder, Position.Midfielder, Position.Forward], a.Select(s => s.Line));
        Assert.Equal([PlayingSide.Left, PlayingSide.Center, PlayingSide.Right, PlayingSide.Left, PlayingSide.Right, PlayingSide.Center], a.Select(s => s.Side));
        Assert.Equal([PlayingSide.Right, PlayingSide.Center, PlayingSide.Left, PlayingSide.Right, PlayingSide.Left, PlayingSide.Center], b.Select(s => s.Side));
    }

    [Fact]
    public void OnlyTheProblemsItCovers()
    {
        var full = SyntheticRosters.Create(1, RosterSpec.Full(4));
        Assert.Throws<ArgumentException>(() => ExactWithoutMatchup.Optimum(full, [5, 4, 3, 2, 1]));
        Assert.Throws<ArgumentException>(() => ExactWithoutMatchup.Optimum(full, [5, 4, 0, 2]));
        Assert.Throws<ArgumentException>(() => ExactWithoutMatchup.Optimum(SyntheticRosters.Create(1, new RosterSpec(4, 7)), NoMatchup));
        Assert.Throws<ArgumentException>(() => ExactWithoutMatchup.Optimum(SyntheticRosters.Create(1, new RosterSpec(4, 8, FixedGuests: 2)), NoMatchup));
    }
}
