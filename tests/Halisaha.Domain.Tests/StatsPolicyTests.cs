using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Skor, gol ve asist (Dilim 30). 2'ye 2 karma maç: Ahmet (organizatör), Mert, Emre üye, Eren +1. Oynanan kadro elle kurulur:
/// A takımı Ahmet ve Mert, B takımı Emre ve Eren.
/// </summary>
public class StatsPolicyTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset At = TestData.CompletedAt.AddHours(1);

    private static Match Played(MatchType type = MatchType.Mixed)
    {
        var match = Match.Create(Ahmet, 1, type, TestData.StartsAt, 4, [new GuestEntry(null, "Eren Er", null)], null, TestData.Now);
        match.AddParticipant(Mert, TestData.Now);
        match.AddParticipant(Emre, TestData.Now);
        match.Complete(Ahmet, TestData.CompletedAt);
        if (type == MatchType.Mixed)
        {
            match.ConfirmPlayedLineup(Ahmet, Teams(match, [Ahmet, Mert], [Emre], guestInA: false), TestData.CompletedAt);
        }

        match.RecordAttendance(Ahmet, Mert, Attendance.Present, TestData.CompletedAt);
        match.RecordAttendance(Ahmet, Emre, Attendance.Present, TestData.CompletedAt);
        match.TakeNotifications();
        return match;
    }

    private static LineupPlan Teams(Match match, Guid[] a, Guid[] b, bool guestInA)
    {
        var slots = Slots(match.PlayedFormationA!);
        var otherSlots = Slots(match.PlayedFormationB!);
        var guest = match.Guests.Single().Id;
        return new LineupPlan(
            match.PlayedFormationA, match.PlayedFormationB,
            [
                .. a.Select((id, i) => new LineupPlacement(id, Team.A, slots[i].Line, slots[i].Order)),
                .. b.Select((id, i) => new LineupPlacement(id, Team.B, otherSlots[i].Line, otherSlots[i].Order)),
            ],
            [guestInA
                ? new GuestPlacement(guest, Team.A, slots[a.Length].Line, slots[a.Length].Order)
                : new GuestPlacement(guest, Team.B, otherSlots[b.Length].Line, otherSlots[b.Length].Order)]);
    }

    private static List<(Position Line, int Order)> Slots(Formation formation) =>
        [.. new[] { Position.Goalkeeper, Position.Defender, Position.Midfielder, Position.Forward }
            .SelectMany(line => Enumerable.Range(0, formation.SlotsFor(line)).Select(order => (line, order)))];

    private static StatLine Line(int goals, int assists = 0) => new(goals, assists);

    private static StatApproval Correct(Guid player, StatLine line) => new(player, line, line);

    private static void Approve(Match match, params StatApproval[] players) => StatsPolicy.Approve(match, Ahmet, players, [], At);

    private static string Fails(Action action) => Assert.Throws<DomainException>(action).Code;

    private static List<(NotificationType, Guid)> Told(Match match) =>
        [.. match.TakeNotifications().Select(n => (n.Type, n.RecipientUserId))];

    // ---- Beyan ----

    [Fact]
    public void APresentPlayer_WritesHisOwn_AndCanChangeItUntilItIsApproved()
    {
        var match = Played();

        StatsPolicy.Declare(match, Mert, Line(2, 1), At);
        StatsPolicy.Declare(match, Mert, Line(3, 0), At);

        var mert = match.ParticipationOf(Mert)!;
        Assert.Equal((Line(3), (StatLine?)null, true), (mert.Declared, mert.Approved, mert.IsAwaitingApproval));

        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(4, 1), At);
        Approve(match, Correct(Mert, Line(3)));
        Assert.Equal("stats.already_approved", Fails(() => StatsPolicy.Declare(match, Mert, Line(4), At)));
    }

    [Fact]
    public void ADeclaration_NeedsNoScore_AndHasNoTeamLimit()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(1, 0), At);

        StatsPolicy.Declare(match, Mert, Line(9, 9), At);

        Assert.Equal(Line(9, 9), match.ParticipationOf(Mert)!.Declared);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(100, 0)]
    [InlineData(0, 100)]
    public void OutOfRange_IsRefused(int goals, int assists)
    {
        Assert.Equal("stats.invalid_value", Fails(() => Line(goals, assists)));
        Assert.Equal("stats.invalid_value", Fails(() => new MatchScore(goals, assists)));
    }

    [Fact]
    public void SomeoneNotOnTheRoster_IsForbidden() =>
        Assert.Equal("stats.not_participant", Fails(() => StatsPolicy.Declare(Played(), Guid.NewGuid(), Line(1), At)));

    [Theory]
    [InlineData(Attendance.Absent)]
    [InlineData(null)]
    public void OnlySomeoneMarkedPresent_CanWrite(Attendance? attendance)
    {
        var match = Match.Create(Ahmet, 1, MatchType.Mixed, TestData.StartsAt, 4, 0, null, TestData.Now);
        match.AddParticipant(Mert, TestData.Now);
        match.Complete(Ahmet, TestData.CompletedAt);
        if (attendance is { } value)
        {
            match.RecordAttendance(Ahmet, Mert, value, TestData.CompletedAt);
        }

        Assert.Equal("stats.not_present", Fails(() => StatsPolicy.Declare(match, Mert, Line(1), At)));
    }

    [Fact]
    public void ThePlayersWindow_IsSevenDays_TheOrganizersFourteen()
    {
        var match = Played();
        var players = TestData.CompletedAt.AddDays(7);
        var organizers = TestData.CompletedAt.AddDays(14);

        StatsPolicy.Declare(match, Mert, Line(1), players);
        Assert.Equal("stats.window_closed", Fails(() => StatsPolicy.Declare(match, Mert, Line(2), players + TestData.Tick)));

        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(1, 0), organizers);
        StatsPolicy.Approve(match, Ahmet, [Correct(Mert, Line(1))], [], organizers);
        Assert.Equal("stats.window_closed", Fails(() => StatsPolicy.EnterScore(match, Ahmet, new MatchScore(2, 0), organizers + TestData.Tick)));
        Assert.Equal("stats.window_closed", Fails(() => StatsPolicy.Approve(match, Ahmet, [], [], organizers + TestData.Tick)));
    }

    [Fact]
    public void BeforeTheMatchIsCompleted_NothingIsOpen()
    {
        var match = TestData.OpenMatch();

        Assert.Equal("stats.match_not_completed", Fails(() => StatsPolicy.Declare(match, Ahmet, Line(1), TestData.Now)));
        Assert.Equal("stats.match_not_completed", Fails(() => StatsPolicy.EnterScore(match, Ahmet, new MatchScore(1, 0), TestData.Now)));
    }

    // ---- Onay ----

    [Fact]
    public void WithoutAScore_NothingCanBeApproved()
    {
        var match = Played();
        StatsPolicy.Declare(match, Mert, Line(1), At);

        Assert.Equal("stats.score_required", Fails(() => Approve(match, Correct(Mert, Line(1)))));
    }

    [Fact]
    public void OnlyTheOrganizer_EntersTheScoreAndApproves()
    {
        var match = Played();

        Assert.Equal("match.not_organizer", Fails(() => StatsPolicy.EnterScore(match, Mert, new MatchScore(1, 0), At)));
        Assert.Equal("match.not_organizer", Fails(() => StatsPolicy.Approve(match, Mert, [], [], At)));
    }

    [Fact]
    public void ACorrection_KeepsWhatThePlayerWrote()
    {
        var match = Played();
        StatsPolicy.Declare(match, Mert, Line(5, 1), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(4, 1), At);

        Approve(match, new StatApproval(Mert, Line(5, 1), Line(3, 1)));

        var mert = match.ParticipationOf(Mert)!;
        Assert.Equal((Line(5, 1), Line(3, 1)), (mert.Declared, mert.Approved));
    }

    [Fact]
    public void TheOrganizersOwnDeclaration_WaitsInTheSameList()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(2, 0), At);

        StatsPolicy.Declare(match, Ahmet, Line(2), At);

        Assert.True(match.ParticipationOf(Ahmet)!.IsAwaitingApproval);
        Approve(match, Correct(Ahmet, Line(2)));
        Assert.Equal(Line(2), match.ParticipationOf(Ahmet)!.Approved);
    }

    [Fact]
    public void GoalsAndAssists_OfEachTeam_CannotPassItsScore_AndTheErrorSaysWhereAndHowMany()
    {
        var match = Played();
        StatsPolicy.Declare(match, Ahmet, Line(2, 0), At);
        StatsPolicy.Declare(match, Mert, Line(3, 1), At);
        StatsPolicy.Declare(match, Emre, Line(1, 3), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(4, 1), At);

        var error = Assert.Throws<DomainException>(() =>
            Approve(match, Correct(Ahmet, Line(2, 0)), Correct(Mert, Line(3, 1)), Correct(Emre, Line(1, 3))));

        Assert.Equal(StatsErrors.ExceedsScoreCode, error.Code);
        Assert.Equal(
            [new StatOverflow(Team.A, StatKind.Goals, 1), new StatOverflow(Team.B, StatKind.Assists, 2)],
            (IReadOnlyList<StatOverflow>)error.Data["overflows"]!);
        Assert.All(match.Participations, p => Assert.Null(p.Approved)); // hepsi ya da hiçbiri
    }

    [Fact]
    public void FewerGoalsThanTheScore_IsFine()
    {
        var match = Played();
        StatsPolicy.Declare(match, Mert, Line(1), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(6, 4), At);

        Approve(match, Correct(Mert, Line(1)));

        Assert.Equal(Line(1), match.ParticipationOf(Mert)!.Approved);
    }

    [Fact]
    public void ApprovedEarlier_AndAPlusOne_CountAgainstTheSameScore()
    {
        var match = Played();
        StatsPolicy.Declare(match, Emre, Line(1), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(0, 2), At);
        Approve(match, Correct(Emre, Line(1)));
        var eren = match.Guests.Single().Id;

        Assert.Equal(StatsErrors.ExceedsScoreCode, Fails(() => StatsPolicy.Approve(match, Ahmet, [], [new GuestStat(eren, Line(2))], At)));
        StatsPolicy.Approve(match, Ahmet, [], [new GuestStat(eren, Line(1, 1))], At);

        Assert.Equal(Line(1, 1), match.Guests.Single().Stats);
    }

    [Fact]
    public void TheScore_CannotDropBelowApprovedGoals()
    {
        var match = Played();
        StatsPolicy.Declare(match, Mert, Line(3), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(3, 0), At);
        Approve(match, Correct(Mert, Line(3)));

        Assert.Equal(StatsErrors.ExceedsScoreCode, Fails(() => StatsPolicy.EnterScore(match, Ahmet, new MatchScore(2, 0), At)));
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(3, 3), At);

        Assert.Equal(new MatchScore(3, 3), match.Score);
    }

    [Fact]
    public void ADeclarationChangedMeanwhile_IsNotApprovedUnseen()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(9, 9), At);
        StatsPolicy.Declare(match, Mert, Line(4), At);

        Assert.Equal("stats.declaration_changed", Fails(() => Approve(match, Correct(Mert, Line(1)))));
    }

    [Fact]
    public void SomeoneWhoWroteNothing_OrDidNotCome_CannotBeApproved()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(9, 9), At);
        Assert.Equal("stats.not_declared", Fails(() => Approve(match, Correct(Mert, Line(1)))));

        StatsPolicy.Declare(match, Mert, Line(1), At);
        match.RecordAttendance(Ahmet, Mert, Attendance.Absent, At);

        Assert.Equal("stats.not_present", Fails(() => Approve(match, Correct(Mert, Line(1)))));
    }

    [Fact]
    public void TheSamePlayerTwice_AndAnUnknownPlusOne_AreRefused()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(9, 9), At);
        StatsPolicy.Declare(match, Mert, Line(1), At);

        Assert.Equal("stats.duplicate_player", Fails(() => Approve(match, Correct(Mert, Line(1)), Correct(Mert, Line(1)))));
        Assert.Equal("match.guest_not_found", Fails(() => StatsPolicy.Approve(match, Ahmet, [], [new GuestStat(Guid.NewGuid(), Line(1))], At)));
    }

    // ---- Sonradan değişenler ----

    [Fact]
    public void MarkedAbsentLater_LosesTheApproval_ButNotTheDeclaration()
    {
        var match = Played();
        StatsPolicy.Declare(match, Mert, Line(1), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(1, 0), At);
        Approve(match, Correct(Mert, Line(1)));

        match.RecordAttendance(Ahmet, Mert, Attendance.Absent, At);
        Assert.Null(match.ParticipationOf(Mert)!.Approved);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(0, 0), At); // artık yer tutmuyor

        match.RecordAttendance(Ahmet, Mert, Attendance.Present, At);
        Assert.True(match.ParticipationOf(Mert)!.IsAwaitingApproval);
        Assert.Equal(Line(1), match.ParticipationOf(Mert)!.Declared);
    }

    [Fact]
    public void MovingAScorerToTheOtherTeam_IsRefused_WhenHisGoalsDoNotFitThere()
    {
        var match = Played();
        StatsPolicy.Declare(match, Mert, Line(3), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(3, 1), At);
        Approve(match, Correct(Mert, Line(3)));

        Assert.Equal(StatsErrors.ExceedsScoreCode,
            Fails(() => match.ConfirmPlayedLineup(Ahmet, Teams(match, [Ahmet, Emre], [Mert], guestInA: false), At)));
        Assert.Equal(Team.A, match.ParticipationOf(Mert)!.PlayedTeam);

        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(3, 3), At);
        match.ConfirmPlayedLineup(Ahmet, Teams(match, [Ahmet, Emre], [Mert], guestInA: false), At);
        Assert.Equal(Team.B, match.ParticipationOf(Mert)!.PlayedTeam);
    }

    [Fact]
    public void InAMatchAgainstOthers_EveryoneIsOurSide()
    {
        var match = Played(MatchType.WithOpponent);
        StatsPolicy.Declare(match, Mert, Line(2), At);
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(1, 5), At);

        var error = Assert.Throws<DomainException>(() => Approve(match, Correct(Mert, Line(2))));

        Assert.Equal([new StatOverflow(Team.A, StatKind.Goals, 1)], (IReadOnlyList<StatOverflow>)error.Data["overflows"]!);
    }

    [Theory]
    [InlineData(3, 1, MatchOutcome.Won, MatchOutcome.Lost)]
    [InlineData(2, 2, MatchOutcome.Drawn, MatchOutcome.Drawn)]
    [InlineData(0, 1, MatchOutcome.Lost, MatchOutcome.Won)]
    public void TheOutcome_IsReadFromTheTeamsSide(int a, int b, MatchOutcome forA, MatchOutcome forB) =>
        Assert.Equal((forA, forB), (new MatchScore(a, b).OutcomeFor(Team.A), new MatchScore(a, b).OutcomeFor(Team.B)));

    // ---- Bildirimler ----

    [Fact]
    public void MarkedPresent_ThePlayerIsAskedOnce_EvenIfTheMarkIsCorrected()
    {
        var match = Match.Create(Ahmet, 1, MatchType.Mixed, TestData.StartsAt, 4, 0, null, TestData.Now);
        match.AddParticipant(Mert, TestData.Now);
        match.Complete(Ahmet, TestData.CompletedAt);
        Assert.Empty(Told(match));

        match.RecordAttendance(Ahmet, Mert, Attendance.Absent, At);
        match.RecordAttendance(Ahmet, Mert, Attendance.Present, At);
        match.RecordAttendance(Ahmet, Mert, Attendance.Absent, At);
        match.RecordAttendance(Ahmet, Mert, Attendance.Present, At);

        Assert.Equal([(NotificationType.StatsRequested, Mert)], Told(match));
    }

    [Fact]
    public void TheOrganizer_IsToldOnce_UntilTheListIsEmptyAgain()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(9, 9), At);

        StatsPolicy.Declare(match, Mert, Line(1), At);
        StatsPolicy.Declare(match, Mert, Line(2), At);
        StatsPolicy.Declare(match, Emre, Line(1), At);
        Assert.Equal([(NotificationType.StatsAwaitingApproval, Ahmet)], Told(match));

        Approve(match, Correct(Mert, Line(2)), Correct(Emre, Line(1)));
        StatsPolicy.Declare(match, Ahmet, Line(1), At); // kendi beyanı kendine haber değil
        Assert.Empty(Told(match));
    }

    [Fact]
    public void TheOrganizersOwnEntry_DoesNotSilenceTheFirstPlayer()
    {
        var match = Played();
        StatsPolicy.Declare(match, Ahmet, Line(1), At);
        Assert.Empty(Told(match));

        StatsPolicy.Declare(match, Mert, Line(1), At);
        StatsPolicy.Declare(match, Emre, Line(1), At);
        Assert.Equal([(NotificationType.StatsAwaitingApproval, Ahmet)], Told(match));
    }

    [Fact]
    public void OnlyACorrectedPlayer_IsTold_AndOncePerCorrection()
    {
        var match = Played();
        StatsPolicy.EnterScore(match, Ahmet, new MatchScore(9, 9), At);
        StatsPolicy.Declare(match, Mert, Line(3), At);
        StatsPolicy.Declare(match, Emre, Line(1), At);
        match.TakeNotifications();

        Approve(match, new StatApproval(Mert, Line(3), Line(2)), Correct(Emre, Line(1)));
        Assert.Equal([(NotificationType.StatsCorrected, Mert)], Told(match));

        Approve(match, new StatApproval(Mert, Line(3), Line(2)));
        Assert.Empty(Told(match));
    }
}
