using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 16: organizatörün kadro düzeni (ArrangeLineup, ResetLineup) ve takım büyüklüğü değişince düzen.</summary>
public sealed class MatchLineupTests
{
    private static readonly Formation F321 = new(3, 2, 1);
    private static readonly Formation F231 = new(2, 3, 1);

    private static Match Mixed() // 7'ye 7, organizatör + Mert + Emre
    {
        var match = TestData.OpenMatch(capacity: 14, externalPlayerCount: 0);
        match.AddParticipant(TestData.Mert, TestData.Now);
        match.AddParticipant(TestData.Emre, TestData.Now);
        return match;
    }

    private static LineupPlacement At(Guid player, Team team, Position line, int order) => new(player, team, line, order);

    [Fact]
    public void TheOrganizer_SavesFormationsAndPlaces_PlayersLeftOutGoBackToTheRule()
    {
        var match = Mixed();
        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, F231, [At(TestData.Mert, Team.B, Position.Forward, 0)]), TestData.Now);

        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F231, F321,
            [At(TestData.Organizer, Team.A, Position.Goalkeeper, 0), At(TestData.Emre, Team.B, Position.Defender, 2)]), TestData.Now);

        Assert.Equal((F231, F321), (match.FormationA, match.FormationB));
        var emre = match.ParticipationOf(TestData.Emre)!;
        Assert.Equal((Team.B, Position.Defender, 2), (emre.Team!.Value, emre.Line!.Value, emre.SlotOrder!.Value));
        var mert = match.ParticipationOf(TestData.Mert)!;
        Assert.Equal((null, null, null), (mert.Team, mert.Line, mert.SlotOrder)); // düzende yok: kural seçer
    }

    [Fact]
    public void OnlyTheOrganizer_BeforeTheStart()
    {
        var match = Mixed();
        var plan = new LineupPlan(F321, F321, []);

        Assert.Equal("match.not_organizer", Assert.Throws<DomainException>(() => match.ArrangeLineup(TestData.Mert, plan, TestData.Now)).Code);
        Assert.Equal("match.started", Assert.Throws<DomainException>(() => match.ArrangeLineup(TestData.Organizer, plan, TestData.StartsAt)).Code);
        Assert.Equal("match.started", Assert.Throws<DomainException>(() => match.ResetLineup(TestData.Organizer, TestData.StartsAt)).Code);
        Assert.Equal("match.not_organizer", Assert.Throws<DomainException>(() => match.ResetLineup(TestData.Mert, TestData.Now)).Code);
    }

    public static TheoryData<string, LineupPlan> BadPlans => new()
    {
        { "lineup.formation_required", new LineupPlan(F321, null, []) },
        { "lineup.invalid_formation", new LineupPlan(F321, new Formation(2, 1, 1), []) }, // 5'li takımın dizilişi
        { "lineup.duplicate_player", new LineupPlan(F321, F321, [At(TestData.Mert, Team.A, Position.Defender, 0), At(TestData.Mert, Team.B, Position.Defender, 0)]) },
        { "lineup.roster_changed", new LineupPlan(F321, F321, [At(Guid.NewGuid(), Team.A, Position.Defender, 0)]) },
        { "lineup.invalid_slot", new LineupPlan(F321, F321, [At(TestData.Mert, Team.A, Position.Forward, 1)]) },   // 3-2-1'de tek forvet
        { "lineup.invalid_slot", new LineupPlan(F321, F321, [At(TestData.Mert, Team.A, Position.Defender, -1)]) },
        { "lineup.invalid_slot", new LineupPlan(F321, F321, [At(TestData.Mert, Team.A, (Position)9, 0)]) },
        { "lineup.slot_taken", new LineupPlan(F321, F321, [At(TestData.Mert, Team.A, Position.Defender, 1), At(TestData.Emre, Team.A, Position.Defender, 1)]) },
    };

    [Theory]
    [MemberData(nameof(BadPlans))]
    public void ABadPlan_IsRefused_AndNothingChanges(string code, LineupPlan plan)
    {
        var match = Mixed();
        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F231, F231, [At(TestData.Emre, Team.A, Position.Forward, 0)]), TestData.Now);

        var exception = Assert.Throws<DomainException>(() => match.ArrangeLineup(TestData.Organizer, plan, TestData.Now));

        Assert.Equal(code, exception.Code);
        Assert.Equal((F231, F231), (match.FormationA, match.FormationB));
        Assert.Equal(Position.Forward, match.ParticipationOf(TestData.Emre)!.Line);
    }

    [Fact]
    public void ATeam_CannotHoldMoreThanTheTeamSize()
    {
        var match = TestData.OpenMatch(capacity: 4, externalPlayerCount: 0); // 2'ye 2
        match.AddParticipant(TestData.Mert, TestData.Now);
        match.AddParticipant(TestData.Emre, TestData.Now);
        var oneOne = new Formation(1, 0, 0);

        var exception = Assert.Throws<DomainException>(() => match.ArrangeLineup(TestData.Organizer, new LineupPlan(oneOne, oneOne,
            [At(TestData.Organizer, Team.A, Position.Goalkeeper, 0), At(TestData.Mert, Team.A, Position.Defender, 0), At(TestData.Emre, Team.A, Position.Goalkeeper, 0)]),
            TestData.Now));

        Assert.Equal("lineup.team_full", exception.Code);
    }

    [Fact]
    public void WithAnOpponent_OnlyOurHalf()
    {
        var match = TestData.OpenMatch(capacity: 7, externalPlayerCount: 0, type: MatchType.WithOpponent);
        match.AddParticipant(TestData.Mert, TestData.Now);

        Assert.Equal("lineup.opponent_half", Assert.Throws<DomainException>(() =>
            match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, F321, []), TestData.Now)).Code);
        Assert.Equal("lineup.opponent_half", Assert.Throws<DomainException>(() =>
            match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, null, [At(TestData.Mert, Team.B, Position.Defender, 0)]), TestData.Now)).Code);

        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, null, [At(TestData.Mert, Team.A, Position.Defender, 0)]), TestData.Now);
        Assert.Equal((F321, (Formation?)null), (match.FormationA, match.FormationB));
    }

    [Fact]
    public void Reset_ClearsEverything()
    {
        var match = Mixed();
        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, F231, [At(TestData.Mert, Team.B, Position.Forward, 0)]), TestData.Now);

        match.ResetLineup(TestData.Organizer, TestData.Now);

        Assert.Equal(((Formation?)null, (Formation?)null), (match.FormationA, match.FormationB));
        Assert.All(match.Participations, p => Assert.Equal((null, null, null), (p.Team, p.Line, p.SlotOrder)));
    }

    [Fact]
    public void ANewTeamSize_DropsFormationsThatNoLongerFit_AndTeamsThatOverflow()
    {
        var match = Mixed(); // 7'ye 7
        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, F231,
            [At(TestData.Organizer, Team.A, Position.Goalkeeper, 0), At(TestData.Mert, Team.A, Position.Defender, 0), At(TestData.Emre, Team.A, Position.Forward, 0)]),
            TestData.Now);

        match.UpdateTeamSize(TestData.Organizer, 2, 0, TestData.Now); // 2'ye 2: A'daki üç kişi sığmaz

        Assert.Equal(((Formation?)null, (Formation?)null), (match.FormationA, match.FormationB));
        Assert.All(match.Participations, p => Assert.Null(p.Team));
    }

    [Fact]
    public void TheSameTeamSize_KeepsTheLineup()
    {
        var match = Mixed();
        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, F231, [At(TestData.Mert, Team.B, Position.Forward, 0)]), TestData.Now);

        match.UpdateTeamSize(TestData.Organizer, 7, 3, TestData.Now); // yalnızca dışarıdan gelen değişti

        Assert.Equal((F321, F231), (match.FormationA, match.FormationB));
        Assert.Equal(Team.B, match.ParticipationOf(TestData.Mert)!.Team);
    }

    [Fact]
    public void ALargerTeam_KeepsPlayersThatFit_AndDropsTheFormationNotInTheNewCatalog()
    {
        var match = Mixed();
        match.ArrangeLineup(TestData.Organizer, new LineupPlan(F321, F231, [At(TestData.Mert, Team.B, Position.Forward, 0)]), TestData.Now);

        match.UpdateTeamSize(TestData.Organizer, 8, 0, TestData.Now);

        Assert.Equal(((Formation?)null, (Formation?)null), (match.FormationA, match.FormationB));
        Assert.Equal((Team.B, Position.Forward), (match.ParticipationOf(TestData.Mert)!.Team!.Value, match.ParticipationOf(TestData.Mert)!.Line!.Value));
    }
}
