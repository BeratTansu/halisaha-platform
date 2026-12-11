using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Oynanan kadro (Dilim 22, N22-1): tamamlanınca saha fotoğraflanır (A), organizatör \"böyle oynadık\" der ya da düzeltir (C).
/// Ahmet organizatör (kaleci), Mert forvet, Emre defans; 4'e 4 karma maç (kapasite 8), adsız iki +1.
/// </summary>
public class PlayedLineupTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset AttendanceDeadline = TestData.CompletedAt + MatchRules.AttendanceWindow;

    private static readonly Dictionary<Guid, Position> Positions = new()
    {
        [Ahmet] = Position.Goalkeeper,
        [Mert] = Position.Forward,
        [Emre] = Position.Defender,
    };

    private static Match OpenMatch(MatchType type = MatchType.Mixed)
    {
        var match = Match.Create(Ahmet, 1, type, TestData.StartsAt, type == MatchType.Mixed ? 8 : 5, 2, null, TestData.Now);
        match.AddParticipant(Mert, TestData.Now);
        match.AddParticipant(Emre, TestData.Now.AddMinutes(1));
        return match;
    }

    private static Match Completed(Match? match = null)
    {
        match ??= OpenMatch();
        match.Complete(Ahmet, Positions, TestData.CompletedAt);
        return match;
    }

    private static (Team?, Position?, int?) PlayedOf(Match match, Guid playerId)
    {
        var p = match.ParticipationOf(playerId)!;
        return (p.PlayedTeam, p.PlayedLine, p.PlayedOrder);
    }

    private static LineupPlan PlanOf(Match match) => new(
        match.PlayedFormationA,
        match.PlayedFormationB,
        [.. match.Participations.Select(p => new LineupPlacement(p.PlayerId, p.PlayedTeam!.Value, p.PlayedLine!.Value, p.PlayedOrder!.Value))],
        [.. match.Guests.Select(g => new GuestPlacement(g.Id, g.PlayedTeam!.Value, g.PlayedLine!.Value, g.PlayedOrder!.Value))]);

    // ---- A: fotoğraf ----

    [Fact]
    public void Complete_WithoutAnArrangement_PhotographsThePitchTheRuleBuilds()
    {
        var match = Completed();

        Assert.Equal(PlayedLineupSource.Plan, match.PlayedLineupSource);
        // Kural: kaleciden forvete, aynı pozisyondan az olan takıma, eşitse az kişili takıma. Ahmet kaleci A, Emre defans B
        // (B boş), Mert forvet A (ikisi de birer kişi: A).
        Assert.Equal((Team.A, Position.Goalkeeper, 0), PlayedOf(match, Ahmet));
        Assert.Equal((Team.B, Position.Defender, 0), PlayedOf(match, Emre));
        Assert.Equal((Team.A, Position.Forward, 0), PlayedOf(match, Mert));
        Assert.All(match.Guests, g => Assert.NotNull(g.PlayedLine));
        Assert.NotNull(match.PlayedFormationA);
        Assert.NotNull(match.PlayedFormationB);
    }

    // Fotoğraf ekranda gördüğün saha: kadro okuma sorgusunun sırasıyla kurulan sahayla aynı.
    [Fact]
    public void Complete_PhotographEqualsTheLineupOfTheReadOrder()
    {
        var match = OpenMatch();
        var roster = RosterOrder.Sort(match.Participations, Ahmet);
        var shown = Lineups.Arrange(match.Type, match.Capacity, match.ExternalPlayerCount,
            [.. roster.Select((p, i) => new LineupPlayer(i, Positions[p.PlayerId], null))]);

        Completed(match);

        foreach (var team in shown.Teams)
        {
            foreach (var group in team.Slots.GroupBy(s => s.Line))
            {
                foreach (var (slot, order) in group.Select((s, i) => (s, i)).Where(x => x.s.PlayerIndex is not null))
                {
                    Assert.Equal((team.Team, slot.Line, order), PlayedOf(match, roster[slot.PlayerIndex!.Value].PlayerId));
                }
            }

            Assert.Equal(team.Formation, team.Team == Team.A ? match.PlayedFormationA : match.PlayedFormationB);
        }
    }

    [Fact]
    public void Complete_KeepsTheOrganizersArrangement_AndDoesNotTouchIt()
    {
        var match = OpenMatch();
        var formation = Formations.For(4)[0]; // 1-1-1
        match.ArrangeLineup(Ahmet, new LineupPlan(formation, formation,
            [new LineupPlacement(Mert, Team.B, Position.Midfielder, 0)]), TestData.Now);

        Completed(match);

        Assert.Equal((Team.B, Position.Midfielder, 0), PlayedOf(match, Mert));
        Assert.Equal((formation, formation), (match.PlayedFormationA, match.PlayedFormationB));
        // Plan aynı kalır: fotoğraf ayrı kolonlarda.
        var mert = match.ParticipationOf(Mert)!;
        Assert.Equal((Team.B, Position.Midfielder, 0), (mert.Team, mert.Line, mert.SlotOrder));
        Assert.Null(match.ParticipationOf(Emre)!.Team);
    }

    [Fact]
    public void Complete_WithOpponent_PlacesEveryoneInOurHalf()
    {
        var match = Completed(OpenMatch(MatchType.WithOpponent));

        Assert.All(match.Participations, p => Assert.Equal(Team.A, p.PlayedTeam));
        Assert.All(match.Guests, g => Assert.Equal(Team.A, g.PlayedTeam));
        Assert.Null(match.PlayedFormationB);
    }

    [Fact]
    public void Complete_WithAMissingPosition_IsAProgrammingError_AndChangesNothing()
    {
        var match = OpenMatch();
        var missing = new Dictionary<Guid, Position>(Positions);
        missing.Remove(Emre);

        Assert.Throws<InvalidOperationException>(() => match.Complete(Ahmet, missing, TestData.CompletedAt));

        Assert.Equal((MatchStatus.Open, (PlayedLineupSource?)null), (match.Status, match.PlayedLineupSource));
    }

    // ---- C: "Böyle mi oynadınız?" ----

    [Fact]
    public void Confirm_WithoutCorrection_KeepsThePhoto_AndMarksItConfirmed()
    {
        var match = Completed();
        var before = PlayedOf(match, Mert);

        match.ConfirmPlayedLineup(Ahmet, null, TestData.CompletedAt.AddHours(1));

        Assert.Equal(PlayedLineupSource.OrganizerConfirmed, match.PlayedLineupSource);
        Assert.Equal(before, PlayedOf(match, Mert));
    }

    [Fact]
    public void Confirm_WithACorrection_RecordsIt_AndLeavesThePlanAlone()
    {
        var match = Completed();
        var plan = PlanOf(match);
        // Mert ile Emre yer değiştirir.
        var mert = plan.Placements.Single(p => p.PlayerId == Mert);
        var emre = plan.Placements.Single(p => p.PlayerId == Emre);
        var corrected = plan with
        {
            Placements = [.. plan.Placements.Where(p => p.PlayerId != Mert && p.PlayerId != Emre),
                mert with { Team = emre.Team, Line = emre.Line, Order = emre.Order },
                emre with { Team = mert.Team, Line = mert.Line, Order = mert.Order }],
        };

        match.ConfirmPlayedLineup(Ahmet, corrected, AttendanceDeadline);

        Assert.Equal(PlayedLineupSource.OrganizerConfirmed, match.PlayedLineupSource);
        Assert.Equal((emre.Team, emre.Line, (int?)emre.Order), PlayedOf(match, Mert));
        Assert.Equal((mert.Team, mert.Line, (int?)mert.Order), PlayedOf(match, Emre));
        Assert.Null(match.ParticipationOf(Mert)!.Line);
    }

    [Fact]
    public void Confirm_ACorrectionThatLeavesSomeoneOut_Is400_AndChangesNothing()
    {
        var match = Completed();
        var plan = PlanOf(match);
        var before = PlayedOf(match, Mert);

        var ex = Assert.Throws<DomainException>(() => match.ConfirmPlayedLineup(Ahmet,
            plan with { Placements = [.. plan.Placements.Where(p => p.PlayerId != Mert)] }, TestData.CompletedAt));
        var guestless = Assert.Throws<DomainException>(() => match.ConfirmPlayedLineup(Ahmet,
            plan with { GuestPlacements = [.. plan.Guests.Skip(1)] }, TestData.CompletedAt));

        Assert.Equal(("lineup.played_incomplete", "lineup.played_incomplete"), (ex.Code, guestless.Code));
        Assert.Equal((PlayedLineupSource.Plan, before), (match.PlayedLineupSource!.Value, PlayedOf(match, Mert)));
    }

    [Fact]
    public void Confirm_ACorrectionWithTwoOnOneSlot_FailsTheLineupRules()
    {
        var match = Completed();
        var plan = PlanOf(match);
        var ahmet = plan.Placements.Single(p => p.PlayerId == Ahmet);
        var clash = plan with
        {
            Placements = [.. plan.Placements.Select(p => p.PlayerId == Mert ? p with { Team = ahmet.Team, Line = ahmet.Line, Order = ahmet.Order } : p)],
        };

        var ex = Assert.Throws<DomainException>(() => match.ConfirmPlayedLineup(Ahmet, clash, TestData.CompletedAt));

        Assert.Equal("lineup.slot_taken", ex.Code);
    }

    [Fact]
    public void Confirm_ByAPlayer_Is403()
    {
        var ex = Assert.Throws<DomainException>(() => Completed().ConfirmPlayedLineup(Mert, null, TestData.CompletedAt));

        Assert.Equal("match.not_organizer", ex.Code);
    }

    [Fact]
    public void Confirm_BeforeCompletion_Is409()
    {
        var ex = Assert.Throws<DomainException>(() => OpenMatch().ConfirmPlayedLineup(Ahmet, null, TestData.CompletedAt));

        Assert.Equal("lineup.played_match_not_completed", ex.Code);
    }

    [Fact]
    public void Confirm_IsOpenUntilTheAttendanceWindowCloses()
    {
        var match = Completed();

        match.ConfirmPlayedLineup(Ahmet, null, AttendanceDeadline);
        var ex = Assert.Throws<DomainException>(() => match.ConfirmPlayedLineup(Ahmet, null, AttendanceDeadline + TestData.Tick));

        Assert.Equal("lineup.played_window_closed", ex.Code);
    }

    // ---- Kadro sırası ----

    [Fact]
    public void RosterOrder_OrganizerFirst_ThenJoinTime_ThenIdText()
    {
        var match = Match.Create(Ahmet, 1, MatchType.Mixed, TestData.StartsAt, 8, 0, null, TestData.Now);
        var late = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var b = Guid.Parse("ffffffff-0000-0000-0000-000000000000");
        var a = Guid.Parse("0fffffff-0000-0000-0000-000000000000");
        match.AddParticipant(late, TestData.Now.AddMinutes(5));
        match.AddParticipant(b, TestData.Now);
        match.AddParticipant(a, TestData.Now);

        var order = RosterOrder.Sort(match.Participations, Ahmet).Select(p => p.PlayerId);

        Assert.Equal([Ahmet, a, b, late], order);
    }
}
