using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Karar 42-4, 42-5 ve 42-7: ilan, teklif ve iki takımın bağlı maçı. Yurt Spor (Ahmet kaptan, Mert yardımcı, Emre) ile Bucak United (Kaan
/// kaptan, Baran yardımcı, Emre): Emre iki takımda da var.
/// </summary>
public class OpponentTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly Guid Kaan = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid Baran = Guid.Parse("88888888-8888-8888-8888-888888888888");
    private static readonly DateTimeOffset Now = TestData.Now;
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly OfferFacts Clean = new(0, false, null, false);
    private static readonly OfferTerms Terms = new(1, Now.AddDays(5), 3, 200, Tempo.Balanced);

    private readonly Squad yurt = Team("Yurt Spor", Ahmet, Mert, Emre);
    private readonly Squad bucak = Team("Bucak United", Kaan, Baran, Emre);

    private static Squad Team(string name, Guid captain, Guid deputy, params Guid[] others)
    {
        var squad = Squad.Create(captain, name, 1, JerseyColor.Blue, null, 0, 0, Now);
        foreach (var id in others.Prepend(deputy))
        {
            squad.AddInvited(id, 0, Now);
        }

        squad.SetDeputy(captain, deputy, true, Now);
        squad.TakeNotifications();
        return squad;
    }

    private static void Fails(string code, Action action) => Assert.Equal(code, Assert.Throws<DomainException>(action).Code);

    private static (NotificationType, Guid)[] Told(INotificationSource source) =>
        [.. source.TakeNotifications().Select(n => (n.Type, n.RecipientUserId))];

    private Match Game(Squad squad, Guid organizer, OfferTerms? terms = null)
    {
        terms ??= Terms;
        var match = Match.Create(organizer, terms.VenueId, MatchType.WithOpponent, terms.StartsAt, terms.TeamSize, 0, null, Now, terms.PricePerPlayer);
        SquadRosters.Open(match, squad, [.. squad.Members.Select(m => m.UserId)], Now);
        match.TakeNotifications();
        return match;
    }

    private (MatchPairing Pairing, Match Yurt, Match Bucak) Paired(bool booked = false)
    {
        var (a, b) = (Game(yurt, Ahmet), Game(bucak, Kaan));
        var pairing = MatchPairing.Join(a, b, Enums.Team.A, booked, Kaan, [Ahmet, Mert], Now);
        a.TakeNotifications();
        b.TakeNotifications();
        return (pairing, a, b);
    }

    // ---- İlan ----

    private SquadAd Post(DateOnly day, AvailabilitySlots slot = AvailabilitySlots.Evening, Guid? actor = null, params SquadAd[] open) =>
        SquadAd.Post(yurt, actor ?? Mert, day, slot, 7, null, open, Istanbul, Now);

    private static DateOnly Day(int ahead) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, Istanbul).DateTime).AddDays(ahead);

    [Theory]
    [InlineData(AvailabilitySlots.Day, 0, 17)]
    [InlineData(AvailabilitySlots.Evening, 0, 21)]
    [InlineData(AvailabilitySlots.Night, 1, 6)]
    [InlineData(AvailabilitySlots.Any, 1, 6)]
    public void AnAd_EndsWithItsPartOfTheDay(AvailabilitySlots slot, int daysAfter, int hour)
    {
        var ad = Post(Day(3), slot);

        var end = TimeZoneInfo.ConvertTime(ad.ExpiresAt, Istanbul);
        Assert.Equal((Day(3 + daysAfter), hour), (DateOnly.FromDateTime(end.DateTime), end.Hour));
        Assert.True(ad.IsOpenAt(ad.ExpiresAt.AddSeconds(-1)));
        Assert.False(ad.IsOpenAt(ad.ExpiresAt));
    }

    [Fact]
    public void AnAd_NeedsAManager_ARealDay_AndIsNotRepeated()
    {
        Fails("squad.not_manager", () => Post(Day(3), actor: Emre));
        Fails("squad_ad.day_in_past", () => Post(Day(-1)));
        Fails("squad_ad.day_too_far", () => Post(Day(31)));
        Fails("squad_ad.invalid_slot", () => Post(Day(3), AvailabilitySlots.Day | AvailabilitySlots.Night));
        var (one, two, three) = (Post(Day(1)), Post(Day(2)), Post(Day(3)));
        Fails("squad_ad.exists", () => Post(Day(1), open: [one]));
        Fails("squad_ad.too_many", () => Post(Day(4), open: [one, two, three]));
    }

    // ---- Teklif ----

    [Fact]
    public void AnOffer_GoesToEveryManager_AndLastsTwoDays_OrUntilAnHourBefore()
    {
        var offer = SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean, Now);
        Assert.Equal([(NotificationType.SquadOfferReceived, Kaan), (NotificationType.SquadOfferReceived, Baran)], Told(bucak));
        Assert.Equal(Now.AddHours(48), offer.ExpiresAt);
        Assert.False(offer.IsOpenAt(Now.AddHours(48)));

        var soon = SquadOffer.SendDirect(yurt, bucak, Mert, Terms with { StartsAt = Now.AddHours(10) }, Clean, Now);
        Assert.Equal(Now.AddHours(9), soon.ExpiresAt);
    }

    [Fact]
    public void AnOffer_IsRefused_ForEveryReasonOnItsOwn()
    {
        Fails("squad.not_manager", () => SquadOffer.SendDirect(yurt, bucak, Emre, Terms, Clean, Now));
        Fails("squad_offer.same_squad", () => SquadOffer.SendDirect(yurt, yurt, Mert, Terms, Clean, Now));
        Fails("squad_offer.too_late", () => SquadOffer.SendDirect(yurt, bucak, Mert, Terms with { StartsAt = Now.AddHours(1) }, Clean, Now));
        Fails("match.start_too_far", () => SquadOffer.SendDirect(yurt, bucak, Mert, Terms with { StartsAt = Now.AddDays(31) }, Clean, Now));
        Fails("squad_offer.unavailable", () => SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean with { CaptainsBlocked = true }, Now));
        Fails("squad_offer.already_pending", () => SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean with { PendingBetween = true }, Now));
        Fails("squad_offer.too_many_pending", () => SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean with { SentPending = 5 }, Now));
    }

    [Fact]
    public void AfterARejection_ADirectOfferWaitsAWeek_ButAnAdCanBeAnswered()
    {
        var rejected = Clean with { LastRejectedAt = Now.AddDays(-7).AddMinutes(1) };
        Fails("squad_offer.unavailable", () => SquadOffer.SendDirect(yurt, bucak, Mert, Terms, rejected, Now));
        SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean with { LastRejectedAt = Now.AddDays(-7) }, Now);

        var ad = SquadAd.Post(bucak, Kaan, Day(5), AvailabilitySlots.Any, 7, null, [], Istanbul, Now);
        Assert.Equal(ad.Id, SquadOffer.SendToAd(yurt, bucak, Mert, ad, Terms, rejected, Now).AdId);
        ad.Close(Now);
        Fails("squad_ad.closed", () => SquadOffer.SendToAd(yurt, bucak, Mert, ad, Terms, Clean, Now));
    }

    [Fact]
    public void OnlyTheReceivingManagers_Answer_AndOnlyOnce()
    {
        var offer = SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean, Now);
        bucak.TakeNotifications();

        Fails("squad_offer.not_found", () => offer.Accept(yurt, bucak, Ahmet, Now)); // gönderen taraf kabul edemez
        Fails("squad.not_manager", () => offer.Accept(yurt, bucak, Emre, Now));
        Fails("squad_offer.not_open", () => offer.Accept(yurt, bucak, Kaan, Now.AddHours(48)));

        offer.Reject(yurt, bucak, Baran, Now);
        Assert.Equal([(NotificationType.SquadOfferRejected, Mert)], Told(yurt));
        Fails("squad_offer.not_open", () => offer.Accept(yurt, bucak, Kaan, Now));
    }

    [Fact]
    public void WhoeverManagesBothTeams_CannotAcceptHisOwnOffer()
    {
        var shared = Team("Kampüs", Baran, Mert);
        var offer = SquadOffer.SendDirect(yurt, shared, Mert, Terms, Clean, Now);

        Fails("squad_offer.same_person", () => offer.Accept(yurt, shared, Mert, Now));
        offer.Accept(yurt, shared, Baran, Now);
        Assert.Equal(SquadOfferStatus.Accepted, offer.Status);
    }

    [Fact]
    public void AnotherTime_IsANewOfferTheOtherWay_WithoutTheWait()
    {
        var offer = SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean, Now);
        var counter = offer.Counter(yurt, bucak, Baran, Terms with { StartsAt = Now.AddDays(6) }, Clean with { PendingBetween = true }, Now);

        Assert.Equal((SquadOfferStatus.Countered, bucak.Id, yurt.Id, Baran), (offer.Status, counter.FromSquadId, counter.ToSquadId, counter.SentById));
        Assert.Contains((NotificationType.SquadOfferReceived, Mert), Told(yurt));
    }

    [Fact]
    public void AnOfferForAReadyMatch_TakesItsTerms_AndCannotBeCountered()
    {
        var ready = Game(bucak, Kaan);
        Fails("squad_ad.closed", () => SquadOffer.SendToMatch(yurt, bucak, Mert, ready, null, Clean, Now));

        ready.SeekOpponent(true, Now);
        var offer = SquadOffer.SendToMatch(yurt, bucak, Mert, ready, 250, Clean, Now);
        Assert.Equal((ready.Id, ready.VenueId, ready.StartsAt, 3, 250), (offer.MatchId, offer.VenueId, offer.StartsAt, offer.TeamSize, offer.PricePerPlayer));
        Fails("squad_offer.cannot_counter", () => offer.Counter(yurt, bucak, Kaan, Terms, Clean, Now));
    }

    [Fact]
    public void ATakenOffer_TellsItsSender_UnlessItHadExpired()
    {
        var offer = SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean, Now);
        var old = SquadOffer.SendDirect(yurt, bucak, Mert, Terms, Clean, Now.AddHours(-48));

        offer.CloseAsTaken(yurt, Now);
        old.CloseAsTaken(yurt, Now);

        Assert.Equal([(NotificationType.SquadOfferClosed, Mert)], Told(yurt));
        Assert.Equal((SquadOfferStatus.Closed, SquadOfferStatus.Closed), (offer.Status, old.Status));
    }

    // ---- Bağ ----

    [Fact]
    public void Joining_TellsBothSides_AndNoMatchJoinsTwice()
    {
        var (a, b) = (Game(yurt, Ahmet), Game(bucak, Kaan));
        b.SeekOpponent(true, Now);
        var pairing = MatchPairing.Join(a, b, Enums.Team.B, venueIsBooked: true, Kaan, [Ahmet, Mert], Now);

        Assert.Equal((b, a, (DateTimeOffset?)null), (a.Opponent, b.Opponent, b.SeeksOpponentSince));
        Assert.Equal([(NotificationType.OpponentFound, Ahmet), (NotificationType.OpponentFound, Mert)], Told(a));
        Assert.NotNull(pairing.VenueBookedAt);
        Fails("squad_ad.closed", () => MatchPairing.Join(Game(yurt, Ahmet), b, Enums.Team.A, false, Kaan, [], Now));
        Fails("match.cannot_seek_opponent", () => a.SeekOpponent(true, Now));
    }

    [Fact]
    public void OnePlayer_IsNeverOnBothSides()
    {
        var (_, ours, theirs) = Paired();
        SquadRosters.Announce(ours, yurt, Ahmet, [Emre], new HashSet<Guid> { Emre }, false, Now);

        Fails("match.on_other_side", () => SquadRosters.Answer(theirs, bucak, Emre, null, true, Now));
        Fails("match.on_other_side", () => SquadRosters.Announce(theirs, bucak, Kaan, [Emre], new HashSet<Guid> { Emre }, false, Now));

        SquadRosters.Answer(ours, yurt, Emre, null, false, Now); // çıktı, artık öbürüne geçebilir
        SquadRosters.Announce(theirs, bucak, Kaan, [Emre], new HashSet<Guid> { Emre }, false, Now);
        Assert.True(theirs.IsParticipant(Emre));
    }

    [Fact]
    public void ACancelledSide_LeavesTheOtherLooking()
    {
        var (_, ours, theirs) = Paired();
        SquadRosters.Announce(theirs, bucak, Kaan, [Baran], new HashSet<Guid> { Baran }, false, Now);
        theirs.TakeNotifications();

        ours.Cancel(Ahmet, Now);

        Assert.Equal((MatchStatus.Open, (Match?)null, Now), (theirs.Status, theirs.Opponent, theirs.SeeksOpponentSince!.Value));
        Assert.Null(ours.PairingId);
        Assert.Equal([(NotificationType.OpponentLost, Kaan), (NotificationType.OpponentLost, Baran)], Told(theirs));
    }

    [Fact]
    public void WhatIsShared_CannotBeChangedAlone_TheRestCan()
    {
        var (_, ours, _) = Paired();

        Fails("match.change_needs_agreement", () => ours.Edit(Ahmet, 1, Now.AddDays(6), null, null, [], Now));
        Fails("match.change_needs_agreement", () => ours.Edit(Ahmet, 2, ours.StartsAt, null, null, [], Now));
        Fails("match.change_needs_agreement", () => ours.UpdateTeamSize(Ahmet, 4, 0, Now));
        ours.UpdateTeamSize(Ahmet, 3, 1, Now);
        ours.Edit(Ahmet, 1, ours.StartsAt, "Formalar bende", 150, [], Now);
        Assert.Equal(("Formalar bende", 150, 1), (ours.Description, ours.PricePerPlayer, ours.ExternalPlayerCount));
    }

    [Fact]
    public void AChange_MovesBothMatches_OnlyWhenTheOtherSideAccepts()
    {
        var (pairing, ours, theirs) = Paired(booked: true);
        var later = Now.AddDays(6);
        Fails("match_change.nothing_changed", () => pairing.ProposeChange(ours, Ahmet, 1, ours.StartsAt, [], Now));

        pairing.ProposeChange(ours, Mert, 2, later, [Kaan, Baran], Now);
        Assert.Equal([(NotificationType.MatchChangeProposed, Kaan), (NotificationType.MatchChangeProposed, Baran)], Told(theirs));
        Assert.Equal(Terms.StartsAt, theirs.StartsAt);
        Fails("match_change.none", () => pairing.AcceptChange(ours, Ahmet, new Dictionary<Guid, IReadOnlyCollection<Guid>>(), Now)); // kendi önerisi
        Fails("match_change.pending", () => pairing.ProposeChange(theirs, Kaan, 3, later, [], Now));

        pairing.AcceptChange(theirs, Kaan, new Dictionary<Guid, IReadOnlyCollection<Guid>> { [ours.Id] = [Emre] }, Now);
        Assert.Equal((2, later, 2, later), (ours.VenueId, ours.StartsAt, theirs.VenueId, theirs.StartsAt));
        Assert.Equal([(NotificationType.MatchChanged, Ahmet), (NotificationType.MatchChanged, Emre)], Told(ours));
        Assert.Null(pairing.VenueBookedAt); // yeni saha yeniden tutulacak
        Fails("match_change.none", () => pairing.DropChange(ours, Ahmet, [], Now));
    }

    [Fact]
    public void ARejectedChange_IsTold_AWithdrawnOneIsNot()
    {
        var (pairing, ours, theirs) = Paired();
        pairing.ProposeChange(ours, Ahmet, 2, ours.StartsAt, [Kaan], Now);
        theirs.TakeNotifications();
        pairing.DropChange(theirs, Kaan, [Ahmet, Mert], Now);
        Assert.Equal([(NotificationType.MatchChangeRejected, Ahmet), (NotificationType.MatchChangeRejected, Mert)], Told(ours));

        pairing.ProposeChange(ours, Ahmet, 2, ours.StartsAt, [Kaan], Now);
        theirs.TakeNotifications();
        pairing.DropChange(ours, Ahmet, [Kaan], Now);
        Assert.Empty(Told(theirs));
        Assert.Null(pairing.ChangeBy);
    }

    [Fact]
    public void TheVenue_IsConfirmedByWhoBroughtIt_AndRemindedOnce()
    {
        var (pairing, ours, theirs) = Paired();
        Fails("match.not_venue_booker", () => pairing.ConfirmVenue(theirs, Kaan, [], Now));

        Assert.False(pairing.RemindBooking([Ahmet, Mert], ours.StartsAt.AddHours(-24).AddSeconds(-1)));
        Assert.True(pairing.RemindBooking([Ahmet, Mert], ours.StartsAt.AddHours(-24)));
        Assert.False(pairing.RemindBooking([Ahmet, Mert], ours.StartsAt.AddHours(-23)));
        Assert.Equal([(NotificationType.VenueBookingReminder, Ahmet), (NotificationType.VenueBookingReminder, Mert)], Told(ours));

        pairing.ConfirmVenue(ours, Mert, [Kaan, Baran], Now);
        pairing.ConfirmVenue(ours, Mert, [Kaan, Baran], Now);
        Assert.Equal([(NotificationType.VenueBooked, Kaan), (NotificationType.VenueBooked, Baran)], Told(theirs));
    }

    // ---- Skor ----

    private static readonly DateTimeOffset Played = Terms.StartsAt.AddHours(2);

    private static void Complete(Match match, DateTimeOffset at) =>
        match.Complete(match.OrganizerUserId, match.Participations.ToDictionary(p => p.PlayerId, _ => Position.Midfielder), at);

    [Fact]
    public void TheScore_CountsOnlyWhenBothAgree_AndEachSideSeesItsOwn()
    {
        var (pairing, ours, theirs) = Paired();
        Fails("stats.match_not_completed", () => pairing.ProposeScore(ours, Ahmet, 5, 3, [], Played));
        Complete(ours, Played);
        ours.TakeNotifications();

        pairing.ProposeScore(ours, Ahmet, 5, 3, [Kaan, Baran], Played);
        Assert.Contains((NotificationType.ScoreProposed, Baran), Told(theirs));
        Assert.Null(ours.Score);
        Fails("score.none_pending", () => pairing.ApproveScore(ours, Ahmet, Played)); // kendi yazdığını onaylayamaz

        pairing.ApproveScore(theirs, Kaan, Played);
        Assert.Equal((new MatchScore(5, 3), new MatchScore(3, 5)), (ours.Score, theirs.Score));
        Assert.Equal([(NotificationType.ScoreAgreed, Ahmet)], Told(ours));
        Fails("score.already_agreed", () => pairing.ProposeScore(ours, Ahmet, 6, 3, [], Played));
    }

    [Fact]
    public void ADifferentScore_TurnsTheQuestionAround_TheSameOneIsAnApproval()
    {
        var (pairing, ours, theirs) = Paired();
        Complete(ours, Played);
        pairing.ProposeScore(ours, Ahmet, 5, 3, [], Played);

        // Kaan kendi maçını daha kapatmadı; yine de itiraz edebilir.
        pairing.ProposeScore(theirs, Kaan, 4, 4, [], Played);
        Assert.Equal((Enums.Team.B, 4, 4), (pairing.ScoreBy, pairing.ScoreA, pairing.ScoreB));

        pairing.ProposeScore(ours, Ahmet, 4, 4, [], Played);
        Assert.Equal(new MatchScore(4, 4), theirs.Score);
    }

    [Fact]
    public void Silence_AcceptsAfterTwoDays_ButNotPastTheTwoWeeks()
    {
        var (pairing, ours, _) = Paired();
        Complete(ours, Played);
        pairing.ProposeScore(ours, Ahmet, 2, 1, [], Played);
        Assert.False(pairing.AcceptSilence(Played.AddHours(48).AddSeconds(-1)));
        Assert.True(pairing.AcceptSilence(Played.AddHours(48)));
        Assert.False(pairing.AcceptSilence(Played.AddHours(49)));

        var (late, mine, _) = Paired();
        Complete(mine, Played);
        late.ProposeScore(mine, Ahmet, 2, 1, [], Played.AddDays(13));
        Assert.False(late.AcceptSilence(Played.AddDays(16)));
        Assert.Null(mine.Score);
        Fails("stats.window_closed", () => late.ApproveScore(mine.Opponent!, Kaan, Played.AddDays(14).AddSeconds(1)));
    }

    // ---- MVP ----

    [Fact]
    public void TheVote_OpensWhenBothCompleted_AtTheLatestTwoDaysAfterTheFirst()
    {
        var first = Played;
        Assert.Equal(first.AddHours(48), MvpWindow.Of(first, true, null)!.Value.OpensAt);
        Assert.Equal(first.AddHours(5), MvpWindow.Of(first, true, first.AddHours(5))!.Value.OpensAt);
        Assert.Equal(first.AddHours(48), MvpWindow.Of(first.AddDays(6), true, first)!.Value.OpensAt);
        Assert.Equal((first, first.AddHours(48)), (MvpWindow.Of(first, false, null)!.Value.OpensAt, MvpWindow.Of(first, false, null)!.Value.ClosesAt));
    }

    private (MatchPairing Pairing, Match Yurt, Match Bucak) PlayedByAll()
    {
        var game = Paired();
        SquadRosters.Announce(game.Yurt, yurt, Ahmet, [Mert], new HashSet<Guid> { Mert }, false, Now);
        SquadRosters.Announce(game.Bucak, bucak, Kaan, [Baran], new HashSet<Guid> { Baran }, false, Now);
        Complete(game.Yurt, Played);
        Complete(game.Bucak, Played);
        game.Yurt.RecordAttendance(Ahmet, Mert, Attendance.Present, Played);
        game.Bucak.RecordAttendance(Kaan, Baran, Attendance.Present, Played);
        game.Yurt.TakeNotifications();
        game.Bucak.TakeNotifications();
        return game;
    }

    private static List<MvpVote> Vote(params (Match Match, Guid Voter, Guid Candidate)[] choices)
    {
        var votes = new List<MvpVote>();
        foreach (var (match, voter, candidate) in choices)
        {
            votes.Add(MvpPolicy.Vote(match, voter, new MvpCandidate(candidate, null), votes, Played));
        }

        return votes;
    }

    [Fact]
    public void OneMvp_AcrossBothTeams_IsWrittenOnlyInHisOwnMatch()
    {
        var (_, ours, theirs) = PlayedByAll();
        var votes = Vote((ours, Ahmet, Baran), (ours, Mert, Baran), (theirs, Kaan, Baran));
        Assert.False(ours.RevealMvp(votes, Played)); // Baran daha oy vermedi

        votes.AddRange(Vote((theirs, Baran, Mert)));
        Assert.True(ours.RevealMvp(votes, Played));

        Assert.Empty(ours.Mvps);
        Assert.Equal(Baran, Assert.Single(theirs.Mvps).PlayerId);
        Assert.Equal((Played, Played), (ours.MvpRevealedAt, theirs.MvpRevealedAt));
        Assert.Equal([(NotificationType.MvpAwarded, Baran)], Told(theirs));
        Assert.False(theirs.RevealMvp(votes, Played));
    }

    [Fact]
    public void ATie_GoesToVotesFromTheOpponent_ThenToTheWinner_ThenToNobody()
    {
        var (_, ours, theirs) = PlayedByAll();
        // Mert'in de Kaan'ın da bir oyu kendi takımından, bir oyu rakipten; skor da yok.
        var even = Vote((ours, Ahmet, Mert), (ours, Mert, Kaan), (theirs, Kaan, Mert), (theirs, Baran, Kaan));
        Assert.Empty(MvpPolicy.Winners(ours, even));

        var (pairing, us, them) = PlayedByAll();
        pairing.ProposeScore(us, Ahmet, 3, 1, [], Played);
        pairing.ApproveScore(them, Kaan, Played);
        Assert.Equal(Mert, Assert.Single(MvpPolicy.Winners(us, Vote((us, Ahmet, Mert), (us, Mert, Kaan), (them, Kaan, Mert), (them, Baran, Kaan)))).PlayerId);
    }

    [Fact]
    public void MoreVotesFromTheOpponent_BreakATie()
    {
        var (_, ours, theirs) = PlayedByAll();
        // Üçünün de bir oyu var; yalnızca Mert'inki rakipten.
        var votes = Vote((theirs, Kaan, Mert), (ours, Mert, Ahmet), (theirs, Baran, Kaan));

        Assert.Equal(Mert, Assert.Single(MvpPolicy.Winners(ours, votes)).PlayerId);
    }
}
