using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 15: the formation catalog and how the roster is laid out on the pitch (teams, formation, slots).</summary>
public class LineupsTests
{
    private const Position GK = Position.Goalkeeper;
    private const Position DF = Position.Defender;
    private const Position MF = Position.Midfielder;
    private const Position FW = Position.Forward;

    [Fact]
    public void EveryTeamSize_HasFormations_ThatFillTheTeam()
    {
        for (var size = 1; size <= 30; size++)
        {
            var formations = Formations.For(size);

            Assert.NotEmpty(formations);
            Assert.All(formations, f => Assert.Equal(size - 1, f.OutfieldPlayers));
        }
    }

    [Fact]
    public void SevenASide_OffersTheKnownShapes_DefaultFirst() =>
        Assert.Equal(["3-2-1", "2-3-1", "2-2-2", "3-1-2"], Formations.For(7).Select(f => f.ToString()));

    [Fact]
    public void AnUncataloguedSize_IsSharedFromTheBack() =>
        Assert.Equal("4-4-3", Formations.For(12).Single().ToString());

    [Fact]
    public void Mixed_SplitsEachPositionAcrossTheTeams_InRosterOrder()
    {
        // Prototype scene: 14-a-side mixed match, ten members and one external.
        var lineup = Arrange(MatchType.Mixed, 14, 1, GK, DF, DF, DF, MF, MF, FW, FW, GK, MF);

        var a = lineup.Teams[0];
        var b = lineup.Teams[1];
        Assert.False(lineup.HasOpponent);
        Assert.Equal((Team.A, Team.B), (a.Team, b.Team));
        Assert.Equal([0, 1, 3, 5, 6], Players(a));
        Assert.Equal([8, 2, 4, 9, 7], Players(b));
        Assert.Equal(7, a.Slots.Count);
        Assert.Equal(7, b.Slots.Count);
    }

    [Fact]
    public void ATeam_TakesTheFormation_WhereMostPlayInTheirOwnPosition()
    {
        // Three midfielders in a 7-a-side team: 2-3-1 puts all of them in midfield, the default 3-2-1 only two.
        var team = Arrange(MatchType.WithOpponent, 7, 0, GK, DF, MF, MF, MF).Teams.Single();

        Assert.Equal("2-3-1", team.Formation.ToString());
        Assert.All(team.Slots.Where(s => s.PlayerIndex is { } i && i >= 2), s => Assert.Equal(MF, s.Line));
    }

    [Fact]
    public void OnATie_TheCatalogOrderWins()
    {
        var team = Arrange(MatchType.WithOpponent, 7, 0, GK).Teams.Single();

        Assert.Equal("3-2-1", team.Formation.ToString());
    }

    [Fact]
    public void APlayerWithoutRoomInTheirLine_GoesToTheNearestLine_BackwardsOnATie()
    {
        // 5-a-side, three midfielders: 1-2-1 fits two; the third has a free defence and a free attack spot, one step away each.
        var team = Arrange(MatchType.WithOpponent, 5, 0, MF, MF, MF).Teams.Single();

        Assert.Equal("1-2-1", team.Formation.ToString());
        Assert.Equal(DF, team.Slots.Single(s => s.PlayerIndex == 2).Line);
    }

    [Fact]
    public void ASecondForward_WithNoRoomUpFront_DropsIntoMidfield()
    {
        // Three forwards: 2-2-2 fits two; the third is one step from midfield, two from defence.
        var team = Arrange(MatchType.WithOpponent, 7, 0, FW, FW, FW).Teams.Single();

        Assert.Equal("2-2-2", team.Formation.ToString());
        Assert.Equal(MF, team.Slots.Single(s => s.PlayerIndex == 2).Line);
    }

    [Fact]
    public void AnExternal_GoesToMidfieldFirst() =>
        Assert.Equal(MF, Arrange(MatchType.WithOpponent, 5, 1).Teams.Single().Slots.Single(s => s.IsExternal).Line);

    [Fact]
    public void Externals_LeaveTheGoalForLast()
    {
        // Four externals in a 5-a-side: midfield, defence, attack; the goal stays empty, so "we need a keeper" shows.
        var team = Arrange(MatchType.WithOpponent, 5, 4).Teams.Single();

        Assert.Equal([DF, DF, MF, FW], team.Slots.Where(s => s.IsExternal).Select(s => s.Line));
        Assert.True(team.Slots.Single(s => s.Line == GK).IsEmpty);
    }

    [Fact]
    public void Externals_GoToTheTeamWithMoreRoom()
    {
        var lineup = Arrange(MatchType.Mixed, 10, 3, GK, DF, MF);

        // A has two members, B one: B gets the first external, then they are level and A gets one, then B again.
        Assert.Equal((1, 2), (lineup.Teams[0].Slots.Count(s => s.IsExternal), lineup.Teams[1].Slots.Count(s => s.IsExternal)));
    }

    [Fact]
    public void WithOpponent_IsOurTeamOnly_TheTopHalfIsTheirs()
    {
        var lineup = Lineups.Arrange(MatchType.WithOpponent, 7, 0, [new LineupPlayer(0, GK, Team.B), new LineupPlayer(1, FW, null)]);

        var team = Assert.Single(lineup.Teams);
        Assert.True(lineup.HasOpponent);
        Assert.Equal(Team.A, team.Team);
        Assert.Equal(7, team.Slots.Count);
        Assert.Equal([0, 1], Players(team).Order());
    }

    [Fact]
    public void AnAssignedTeam_IsKept()
    {
        // Two goalkeepers would split; Burak was put in A by hand, so both keepers stay in A.
        var lineup = Lineups.Arrange(MatchType.Mixed, 4, 0, [new LineupPlayer(0, GK, Team.A), new LineupPlayer(1, GK, Team.A)]);

        Assert.Equal([0, 1], Players(lineup.Teams[0]).Order());
        Assert.Empty(Players(lineup.Teams[1]));
    }

    [Fact]
    public void AFullTeam_TakesNoOne_EvenWhenItLacksThatPosition()
    {
        // 2-a-side: A has a keeper and a defender; B has a forward. A second forward belongs in A by position, but A is full.
        var lineup = Lineups.Arrange(MatchType.Mixed, 4, 0,
            [new LineupPlayer(0, GK, Team.A), new LineupPlayer(1, DF, Team.A), new LineupPlayer(2, FW, Team.B), new LineupPlayer(3, FW, null)]);

        Assert.Contains(3, Players(lineup.Teams[1]));
    }

    [Theory]
    [InlineData(MatchType.Mixed, 14, 2)]
    [InlineData(MatchType.Mixed, 2, 0)]
    [InlineData(MatchType.WithOpponent, 3, 1)]
    [InlineData(MatchType.WithOpponent, 9, 0)]
    public void EveryRosterPlayer_IsOnThePitchExactlyOnce(MatchType type, int capacity, int externals)
    {
        var positions = Enumerable.Range(0, capacity - externals).Select(i => (Position)(i % 4 + 1)).ToArray();

        var lineup = Arrange(type, capacity, externals, positions);

        var slots = lineup.Teams.SelectMany(t => t.Slots).ToList();
        Assert.Equal(Enumerable.Range(0, positions.Length), slots.Where(s => s.PlayerIndex is not null).Select(s => s.PlayerIndex!.Value).Order());
        Assert.Equal(externals, slots.Count(s => s.IsExternal));
        Assert.Equal(capacity, slots.Count);
    }

    [Fact]
    public void AnOverfullRoster_GrowsThePitch_NoOneIsDropped()
    {
        var team = Arrange(MatchType.WithOpponent, 2, 1, GK, FW, FW).Teams.Single();

        Assert.Equal(4, team.Slots.Count);
        Assert.Equal([0, 1, 2], Players(team).Order());
    }

    [Fact]
    public void SlotsRun_FromTheGoal_ToTheAttack()
    {
        var team = Arrange(MatchType.WithOpponent, 7, 0, FW, DF, GK).Teams.Single();

        Assert.Equal([GK, DF, DF, DF, MF, MF, FW], team.Slots.Select(s => s.Line));
    }

    // ---- Dilim 16: organizatörün düzeni ----

    [Fact]
    public void AChosenFormation_IsUsed_EvenWhenAnotherFitsBetter()
    {
        // Three midfielders would pick 2-3-1; the organizer chose 3-2-1.
        var team = Lineups.Arrange(MatchType.WithOpponent, 7, 0,
            [new LineupPlayer(0, GK, null), new LineupPlayer(1, MF, null), new LineupPlayer(2, MF, null), new LineupPlayer(3, MF, null)],
            formationA: new Formation(3, 2, 1)).Teams.Single();

        Assert.Equal("3-2-1", team.Formation.ToString());
    }

    [Fact]
    public void AChosenFormation_ThatNoLongerFitsTheTeamSize_IsIgnored()
    {
        var team = Lineups.Arrange(MatchType.WithOpponent, 5, 0, [new LineupPlayer(0, GK, null)], formationA: new Formation(3, 2, 1)).Teams.Single();

        Assert.Equal("2-1-1", team.Formation.ToString()); // 5'li takımın varsayılanı
    }

    [Fact]
    public void APlacedPlayer_SitsExactlyWhereTheOrganizerPutHim()
    {
        // Mert is a forward but was put on the right of the defence (third defence slot).
        var team = Lineups.Arrange(MatchType.WithOpponent, 7, 0,
            [new LineupPlayer(0, GK, Team.A, GK, 0), new LineupPlayer(1, FW, Team.A, DF, 2)],
            formationA: new Formation(3, 2, 1)).Teams.Single();

        var defence = team.Slots.Where(s => s.Line == DF).ToList();
        Assert.Equal([null, null, 1], defence.Select(s => s.PlayerIndex));
        Assert.True(team.Slots.Single(s => s.Line == FW).IsEmpty); // his own line stays empty
    }

    [Fact]
    public void ANewcomer_TakesAFreeSlot_WithoutMovingThePlacedPlayers()
    {
        // Ahmet placed on the first midfield slot; Emre (midfielder) joins later with no place: he takes the second.
        var team = Lineups.Arrange(MatchType.WithOpponent, 7, 0,
            [new LineupPlayer(0, MF, Team.A, MF, 1), new LineupPlayer(1, MF, null)], formationA: new Formation(3, 2, 1)).Teams.Single();

        Assert.Equal([1, 0], team.Slots.Where(s => s.Line == MF).Select(s => s.PlayerIndex));
    }

    [Fact]
    public void APlaceThatNoLongerExists_FallsBackToTheChosenLine()
    {
        // Saved on the third defence slot of 3-2-1; the formation became 2-3-1 (two defenders): he stays in defence.
        var team = Lineups.Arrange(MatchType.WithOpponent, 7, 0,
            [new LineupPlayer(0, FW, Team.A, DF, 2)], formationA: new Formation(2, 3, 1)).Teams.Single();

        Assert.Equal(DF, team.Slots.Single(s => s.PlayerIndex == 0).Line);
    }

    [Fact]
    public void IsManual_OnlyWhenSomethingWasChosen_AndTheCatalogComesAlong()
    {
        var auto = Arrange(MatchType.Mixed, 14, 0, GK, DF);
        var manual = Lineups.Arrange(MatchType.Mixed, 14, 0, [new LineupPlayer(0, GK, Team.B)]);

        Assert.False(auto.IsManual);
        Assert.True(manual.IsManual);
        Assert.Equal(["3-2-1", "2-3-1", "2-2-2", "3-1-2"], auto.Formations.Select(f => f.ToString()));
    }

    [Theory]
    [InlineData("3-2-1", true)]
    [InlineData("10-0-0", true)]
    [InlineData("3-2", false)]
    [InlineData("3-2-x", false)]
    [InlineData("-3-2-1", false)]
    [InlineData(null, false)]
    public void Formation_IsReadFromItsName(string? text, bool ok)
    {
        Assert.Equal(ok, Formation.TryParse(text, out var formation));
        if (ok)
        {
            Assert.Equal(text, formation.ToString());
        }
    }

    [Fact]
    public void AGuestWithATeamButNoPosition_StaysOnThatTeam_InTheGuestFillOrder()
    {
        // Dilim 18: dengeleme önerisi +1'e yalnızca takım verir; pozisyonu bilinmiyorsa takımındaki ilk boş orta saha yerine.
        var lineup = Lineups.Arrange(MatchType.Mixed, 14, [new LineupGuest(0, null, Team.B)], [new LineupPlayer(0, Position.Midfielder, Team.A)]);

        var b = lineup.Teams.Single(t => t.Team == Team.B);
        var slot = Assert.Single(b.Slots, s => s.GuestIndex == 0);
        Assert.Equal(Position.Midfielder, slot.Line);
        Assert.DoesNotContain(lineup.Teams.Single(t => t.Team == Team.A).Slots, s => s.GuestIndex == 0);
    }

    private static Lineup Arrange(MatchType type, int capacity, int externals, params Position[] positions) =>
        Lineups.Arrange(type, capacity, externals, [.. positions.Select((p, i) => new LineupPlayer(i, p, null))]);

    private static int[] Players(TeamLineup team) => [.. team.Slots.Where(s => s.PlayerIndex is not null).Select(s => s.PlayerIndex!.Value)];
}
