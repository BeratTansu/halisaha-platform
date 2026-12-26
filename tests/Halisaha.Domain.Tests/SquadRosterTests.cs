using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>Karar 42-6 ve 42-8: takım maçı, "var mısın?", kadronun açıklanması, maçın devri. Maç 3'e 3: Ahmet + 2 yer.</summary>
public class SquadRosterTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly Guid Selim = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid Outsider = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly DateTimeOffset Now = TestData.Now;

    private readonly Squad squad = SquadTests.YurtSpor(Mert, Emre, Selim);
    private readonly Match match;

    public SquadRosterTests()
    {
        match = Match.Create(Ahmet, 1, MatchType.WithOpponent, Now.AddDays(5), 3, 0, null, Now, tempo: Tempo.Casual);
        SquadRosters.Open(match, squad, [Ahmet, Mert, Emre, Selim], Now);
        match.TakeNotifications();
    }

    private static void Fails(string code, Action action) => Assert.Equal(code, Assert.Throws<DomainException>(action).Code);

    private (NotificationType, Guid)[] Told() => [.. match.TakeNotifications().Select(n => (n.Type, n.RecipientUserId))];

    private void Announce(Guid actor, Guid[] chosen, Guid[] coming, bool list = false) =>
        SquadRosters.Announce(match, squad, actor, chosen, coming.ToHashSet(), list, Now);

    [Fact]
    public void ATeamMatch_AsksEveryActiveMember_ButTheOrganizer_AndIsNotListed()
    {
        var fresh = Match.Create(Ahmet, 1, MatchType.Mixed, Now.AddDays(5), 6, 0, null, Now);

        SquadRosters.Open(fresh, squad, [Ahmet, Mert, Emre], Now); // Selim askıda

        Assert.Equal((squad.Id, false), (fresh.SquadId, fresh.IsListed));
        Assert.Equal([(NotificationType.SquadMatchCall, Mert), (NotificationType.SquadMatchCall, Emre)],
            fresh.TakeNotifications().Select(n => (n.Type, n.RecipientUserId)));
    }

    [Fact]
    public void OnlyAManager_OpensATeamMatch()
    {
        var mertsMatch = Match.Create(Mert, 1, MatchType.Mixed, Now.AddDays(5), 6, 0, null, Now);

        Fails("squad.not_manager", () => SquadRosters.Open(mertsMatch, squad, [Ahmet], Now));
        Assert.Null(mertsMatch.SquadId);
    }

    [Fact]
    public void AMatchWithoutATeam_IsListed() => Assert.True(TestData.OpenMatch().IsListed);

    // ---- Cevap ----

    [Fact]
    public void Saying_Coming_DoesNotPutYouOnTheRoster_AndCanBeChanged()
    {
        var answer = SquadRosters.Answer(match, squad, Mert, null, true, Now);
        Assert.Equal((true, false), (answer.IsComing, match.IsParticipant(Mert)));

        Assert.Same(answer, SquadRosters.Answer(match, squad, Mert, answer, false, Now.AddHours(1)));
        Assert.Equal((false, Now.AddHours(1)), (answer.IsComing, answer.AnsweredAt));
    }

    [Fact]
    public void AStranger_CannotAnswer_AndNobodyAfterTheStart()
    {
        Fails("match.not_squad_member", () => SquadRosters.Answer(match, squad, Outsider, null, true, Now));
        Fails("match.started", () => SquadRosters.Answer(match, squad, Mert, null, true, match.StartsAt));
    }

    [Fact]
    public void APlayerOnTheRoster_WhoSaysNo_LeavesTheMatch_AndTheOrganizerHears()
    {
        Announce(Ahmet, [Mert], [Mert]);
        match.TakeNotifications();

        SquadRosters.Answer(match, squad, Mert, null, false, Now);

        Assert.False(match.IsParticipant(Mert));
        Assert.Equal([(NotificationType.PlayerLeft, Ahmet)], Told());
        Fails("match.organizer_cannot_withdraw", () => SquadRosters.Answer(match, squad, Ahmet, null, false, Now));
    }

    // ---- Kadro ----

    [Fact]
    public void TheFirstAnnouncement_TellsTheChosen_AndThoseWhoCameForward()
    {
        Announce(Ahmet, [Mert, Emre], [Mert, Emre, Selim]);

        Assert.Equal([Ahmet, Mert, Emre], match.Participations.Select(p => p.PlayerId));
        Assert.Equal(Now, match.RosterAnnouncedAt);
        Assert.Equal(
            [(NotificationType.SquadRosterChosen, Mert), (NotificationType.SquadRosterChosen, Emre), (NotificationType.SquadRosterNotChosen, Selim)],
            Told());
    }

    [Fact]
    public void ALaterChange_TellsOnlyThoseWhoEnterOrLeave()
    {
        Announce(Ahmet, [Mert, Emre], [Mert, Emre, Selim]);
        match.TakeNotifications();

        Announce(Ahmet, [Mert, Selim], [Mert, Emre, Selim]);

        Assert.Equal([(NotificationType.RemovedFromRoster, Emre), (NotificationType.SquadRosterChosen, Selim)], Told());
    }

    [Fact]
    public void OnlySomeoneWhoIsComing_CanBeChosen()
    {
        Fails("match.player_not_coming", () => Announce(Ahmet, [Mert], [Emre]));
        Fails("match.player_not_coming", () => Announce(Ahmet, [Outsider], [Outsider])); // cevabı olsa da üye değil
        Assert.Null(match.RosterAnnouncedAt);
    }

    [Fact]
    public void TheRoster_CannotExceedTheCapacity_AndNothingChanges()
    {
        Fails("match.full", () => Announce(Ahmet, [Mert, Emre, Selim], [Mert, Emre, Selim]));

        Assert.Single(match.Participations);
        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void ADeputy_AnnouncesToo_APlayerDoesNot()
    {
        Fails("squad.not_manager", () => Announce(Mert, [Mert], [Mert]));
        squad.SetDeputy(Ahmet, Mert, true, Now);

        Announce(Mert, [Mert], [Mert]);

        Assert.True(match.IsParticipant(Mert));
        Assert.True(match.IsParticipant(Ahmet)); // organizatör listede yazmasa da kalır
        Fails("match.started", () => SquadRosters.Announce(match, squad, Mert, [], new HashSet<Guid>(), false, match.StartsAt));
    }

    [Fact]
    public void OpenSpots_AreListedOnlyWhenAsked_AndTheListingClosesWhenFull()
    {
        Announce(Ahmet, [], []);
        Fails("match.not_listed", () => RequestPolicy.Apply(match, Outsider, [], Now));

        Announce(Ahmet, [Mert], [Mert], list: true);
        var application = RequestPolicy.Apply(match, Outsider, [], Now);
        RequestPolicy.Accept(match, application, Ahmet, Now);
        Assert.Equal((true, false), (match.IsFull, match.IsListed));

        match.Withdraw(Mert, Now); // yer açıldı: kendiliğinden ilana dönmez
        Assert.False(match.IsListed);
    }

    [Fact]
    public void AFullRoster_IsNeverListed()
    {
        Announce(Ahmet, [Mert, Emre], [Mert, Emre], list: true);

        Assert.False(match.IsListed);
    }

    [Fact]
    public void AnOutsider_StaysWhenTheRosterChanges()
    {
        Announce(Ahmet, [Mert], [Mert], list: true);
        RequestPolicy.Accept(match, RequestPolicy.Apply(match, Outsider, [], Now), Ahmet, Now);

        Announce(Ahmet, [Emre], [Mert, Emre]);

        Assert.Equal([Ahmet, Outsider, Emre], match.Participations.Select(p => p.PlayerId));
        Fails("match.full", () => Announce(Ahmet, [Mert, Emre], [Mert, Emre])); // yeri dışarıdan gelen tutuyor
    }

    // ---- Devir ----

    [Fact]
    public void HandingOver_KeepsTheOldOrganizerOnTheRoster()
    {
        squad.SetDeputy(Ahmet, Mert, true, Now);

        SquadRosters.HandOver(match, squad, Ahmet, Mert, Now);

        Assert.True(match.IsOrganizer(Mert));
        Assert.Equal([Ahmet, Mert], match.Participations.Select(p => p.PlayerId));
        Assert.Equal([(NotificationType.MatchHandedOver, Mert)], Told());
        match.Withdraw(Ahmet, Now); // artık ayrılabilir
    }

    [Fact]
    public void AMatch_GoesOnlyToAManager_FromTheOrganizerOrTheCaptain()
    {
        Fails("match.successor_not_manager", () => SquadRosters.HandOver(match, squad, Ahmet, Mert, Now));
        squad.SetDeputy(Ahmet, Mert, true, Now);
        Fails("squad.not_captain", () => SquadRosters.HandOver(match, squad, Mert, Mert, Now));

        SquadRosters.HandOver(match, squad, Ahmet, Mert, Now);
        SquadRosters.HandOver(match, squad, Ahmet, Ahmet, Now); // kaptan geri alır
        Assert.True(match.IsOrganizer(Ahmet));
    }

    [Fact]
    public void WhenTheOrganizerLeavesTheTeam_AManagerOnTheRosterTakesTheMatch()
    {
        squad.SetDeputy(Ahmet, Emre, true, Now);
        Announce(Ahmet, [Emre], [Emre]);
        squad.Depart(Ahmet, new HashSet<Guid> { Mert, Emre, Selim }, false, Now);

        SquadRosters.LeaveWithSquad(match, squad, Ahmet, Now);

        Assert.Equal([Emre], match.Participations.Select(p => p.PlayerId));
        Assert.True(match.IsOrganizer(Emre));
    }

    [Fact]
    public void WithNoManagerOnTheRoster_TheNewCaptainTakesTheEmptyPlace_EvenInAFullMatch()
    {
        Announce(Ahmet, [Emre, Selim], [Emre, Selim]);
        Assert.True(match.IsFull);
        squad.Depart(Ahmet, new HashSet<Guid> { Mert, Emre, Selim }, false, Now); // en eski üye Mert kaptan, kadroda değil

        var outcome = AccountDeletion.Apply(Ahmet, [match], [], Now, [squad]);

        Assert.Equal((0, 1), (outcome.CancelledMatches, outcome.LeftMatches));
        Assert.Equal((MatchStatus.Open, true), (match.Status, match.IsOrganizer(Mert)));
        Assert.Equal([Emre, Selim, Mert], match.Participations.Select(p => p.PlayerId));
    }

    [Fact]
    public void WhenTheTeamClosesWithItsOnlyMember_TheMatchIsCancelled()
    {
        squad.Depart(Ahmet, new HashSet<Guid>(), false, Now);

        AccountDeletion.Apply(Ahmet, [match], [], Now, [squad]);

        Assert.Equal(MatchStatus.Cancelled, match.Status);
    }

    // ---- Hatırlatma, iptal, haftalık ----

    [Fact]
    public void TheManagers_AreRemindedOnce_48HoursBefore_IfTheRosterIsNotAnnounced()
    {
        var due = match.StartsAt - SquadRosters.ReminderBefore;
        Assert.False(SquadRosters.Remind(match, [Ahmet], due - TestData.Tick));
        Assert.True(SquadRosters.Remind(match, [Ahmet, Mert], due));
        Assert.False(SquadRosters.Remind(match, [Ahmet], due));
        Assert.Equal([(NotificationType.SquadRosterReminder, Ahmet), (NotificationType.SquadRosterReminder, Mert)], Told());
    }

    [Fact]
    public void AnAnnouncedRoster_NeedsNoReminder()
    {
        Announce(Ahmet, [], []);

        Assert.False(SquadRosters.Remind(match, [Ahmet], match.StartsAt.AddHours(-1)));
    }

    [Fact]
    public void Cancelling_TellsThoseWhoSaidTheyWereComing_Once()
    {
        Announce(Ahmet, [Mert], [Mert, Emre]);
        match.TakeNotifications();

        match.Cancel(Ahmet, Now, [Mert, Emre]);

        Assert.Equal([(NotificationType.MatchCancelled, Mert), (NotificationType.MatchCancelled, Emre)], Told());
    }

    [Fact]
    public void NextWeeksMatch_BelongsToTheTeam_UnlistedAndUnannounced()
    {
        match.SetRepeatsWeekly(Ahmet, true, Now);
        Announce(Ahmet, [Mert], [Mert], list: true);

        var next = match.OpenNextWeek(match.StartsAt.AddHours(2))!;

        Assert.Equal((squad.Id, false, null, Tempo.Casual), (next.SquadId, next.IsListed, next.RosterAnnouncedAt, next.Tempo));
        Assert.Equal([Ahmet], next.Participations.Select(p => p.PlayerId));
    }

    [Fact]
    public void Tempo_IsCheckedAndEdited()
    {
        Fails("match.invalid_tempo", () => Match.Create(Ahmet, 1, MatchType.Mixed, Now.AddDays(1), 6, 0, null, Now, tempo: (Tempo)9));

        match.Edit(Ahmet, 1, match.StartsAt, null, null, [], Now, Tempo.Balanced);

        Assert.Equal(Tempo.Balanced, match.Tempo);
        Assert.Empty(match.TakeNotifications()); // havası değişti diye kimse rahatsız edilmez
    }
}
