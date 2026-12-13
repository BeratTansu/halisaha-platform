using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Experiments.Tests;

public sealed class CurrentMethodTests
{
    [Theory]
    [InlineData(5, 10, 2, 0)]
    [InlineData(7, 13, 2, 2)]
    [InlineData(11, 22, 1, 0)]
    public void PlacesEveryone_InTheTeamsOfTheDilim18Search(int teamSize, int players, int keepers, int fixedGuests)
    {
        var problem = SyntheticRosters.Create(teamSize, new RosterSpec(teamSize, players, keepers, fixedGuests));
        var teams = TeamBalancer.Balance(teamSize, [.. problem.Players.Select(p => new BalanceCandidate(p.Id, p.IsGuest, p.Primary, p.Strength, p.CurrentTeam, p.FixedTeam))]).Teams;

        var arrangement = CurrentMethod.Arrange(problem);

        Assert.Equal(problem.Players.Select(p => p.Id).Order(), arrangement.Slots.OfType<Guid>().Order());
        Assert.All(problem.Players, p => Assert.Equal(teams[p.Id], arrangement.TeamOf(p.Id)));
        Assert.Contains(arrangement.FormationA, Formations.For(teamSize));
        _ = BalanceCriteria.Evaluate(problem, arrangement);
    }

    [Fact]
    public void TheOnlyKeeper_IsInGoal()
    {
        var problem = SyntheticRosters.Create(3, RosterSpec.Full(6, keepers: 1));
        var keeper = problem.Players.Single(p => p.Primary == Position.Goalkeeper).Id;

        var arrangement = CurrentMethod.Arrange(problem);

        Assert.Contains(keeper, new[] { arrangement.Slots[0], arrangement.Slots[6] });
    }
}
