using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using static Halisaha.Domain.Tests.TestData;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>Haftalık maç ve hatırlatma (Dilim 35): anahtar, yeni haftanın maçı, kime sorulacağı, "varım" ve hatırlatma.</summary>
public sealed class WeeklyMatchTests
{
    private static readonly DateTimeOffset OpensAt = StartsAt.AddHours(2);

    private static Match WeeklyMatch()
    {
        var match = OpenMatch();
        match.SetRepeatsWeekly(Organizer, true, Now);
        return match;
    }

    private static DomainException Refused(Action act, DomainErrorKind kind, string code)
    {
        var exception = Assert.Throws<DomainException>(act);
        Assert.Equal((kind, code), (exception.Kind, exception.Code));
        return exception;
    }

    [Fact]
    public void OnlyTheOrganizerSwitchesIt()
    {
        var match = OpenMatch();

        Refused(() => match.SetRepeatsWeekly(Mert, true, Now), DomainErrorKind.Forbidden, "match.not_organizer");

        Assert.False(match.RepeatsWeekly);
    }

    [Fact]
    public void ItCanBeSwitchedOnUntilSevenDaysAfterTheStart_AndOffAnytime()
    {
        var match = OpenMatch();
        match.SetRepeatsWeekly(Organizer, true, StartsAt.AddDays(7));
        match.SetRepeatsWeekly(Organizer, true, StartsAt.AddDays(7) + Tick); // zaten açık: tekrar basmak hata değil
        match.SetRepeatsWeekly(Organizer, false, StartsAt.AddDays(9));

        Refused(() => match.SetRepeatsWeekly(Organizer, true, StartsAt.AddDays(7) + Tick), DomainErrorKind.Conflict, "match.weekly_window_closed");
    }

    [Fact]
    public void TwoHoursAfterTheStart_TheSameMatchOpensSevenDaysLater_WithOnlyTheOrganizer()
    {
        var match = Match.Create(Organizer, 7, MatchType.WithOpponent, StartsAt, 6, 2, "Kramponsuz gelmeyin.", Now, pricePerPlayer: 300);
        match.SetRepeatsWeekly(Organizer, true, Now);
        match.AddParticipant(Mert, Now);

        Assert.Null(match.OpenNextWeek(OpensAt - Tick));
        var next = match.OpenNextWeek(OpensAt)!;

        Assert.Equal(StartsAt.AddDays(7), next.StartsAt);
        Assert.Equal(
            (7, MatchType.WithOpponent, 6, "Kramponsuz gelmeyin.", (int?)300, match.Id),
            (next.VenueId, next.Type, next.Capacity, next.Description, next.PricePerPlayer, next.PreviousMatchId));
        Assert.Equal(0, next.ExternalPlayerCount);
        Assert.Equal(Organizer, Assert.Single(next.Participations).PlayerId);
        Assert.Equal((true, false, OpensAt), (next.RepeatsWeekly, match.RepeatsWeekly, match.NextOpenedAt));
        var told = Assert.Single(next.TakeNotifications());
        Assert.Equal((NotificationType.WeeklyOpened, Organizer, (Guid?)null), (told.Type, told.RecipientUserId, told.ActorUserId));
    }

    [Fact]
    public void ItOpensOnce_AndThenTheSwitchBelongsToTheNewMatch()
    {
        var match = WeeklyMatch();
        Assert.NotNull(match.OpenNextWeek(OpensAt));

        Assert.Null(match.OpenNextWeek(OpensAt));
        Refused(() => match.SetRepeatsWeekly(Organizer, true, OpensAt), DomainErrorKind.Conflict, "match.next_week_opened");
        Refused(() => match.SetRepeatsWeekly(Organizer, false, OpensAt), DomainErrorKind.Conflict, "match.next_week_opened");
    }

    [Fact]
    public void WithoutRepetitionNothingOpens() => Assert.Null(OpenMatch().OpenNextWeek(OpensAt));

    [Fact]
    public void CancellingOneWeekDoesNotEndTheSeries()
    {
        var match = WeeklyMatch();
        match.Cancel(Organizer, Now);

        Assert.Equal(MatchStatus.Open, match.OpenNextWeek(OpensAt)!.Status);
    }

    [Theory]
    [InlineData(2, 7)] // her zamanki: iki saat sonra
    [InlineData(6 * 24, 7)] // tam bir gün kala: yetişir
    [InlineData(6 * 24 + 1, 14)] // 23 saat kala kimse toplanamaz: bir sonraki hafta
    [InlineData(20 * 24, 21)] // uygulama üç hafta kapalıydı: geçmişte maç açılmaz
    public void ALateRunSkipsWeeksThatAreTooClose(int hoursAfterStart, int expectedDays) =>
        Assert.Equal(StartsAt.AddDays(expectedDays), WeeklyMatches.NextStart(StartsAt, StartsAt.AddHours(hoursAfterStart)));

    [Fact]
    public void RegularsAreTheLastRoster_ThenTheWeekBefore_WithoutTheOrganizerAndTheRemoved()
    {
        var (can, burak) = (Guid.NewGuid(), Guid.NewGuid());

        var regulars = WeeklyMatches.Regulars(Organizer, [Organizer, Emre, Mert], [Organizer, Mert, can, burak], new HashSet<Guid> { burak });

        Assert.Equal([Emre, Mert, can], regulars);
    }

    [Fact]
    public void StoppingTellsTheOrganizerOnlyWhenAsked()
    {
        var (told, silent, off) = (WeeklyMatch(), WeeklyMatch(), OpenMatch());

        told.StopRepeating(tellOrganizer: true, Now);
        silent.StopRepeating(tellOrganizer: false, Now);
        off.StopRepeating(tellOrganizer: true, Now);

        Assert.Equal(NotificationType.WeeklyStopped, Assert.Single(told.TakeNotifications()).Type);
        Assert.Empty(silent.TakeNotifications());
        Assert.Empty(off.TakeNotifications());
        Assert.False(told.RepeatsWeekly || silent.RepeatsWeekly);
    }

    [Fact]
    public void RegularsAreAsked_NoMoreThanTheFreeSpots_InOrder()
    {
        var match = OpenMatch(capacity: 4, externalPlayerCount: 1); // organizatör + 1 dışarıdan: iki yer
        var can = Guid.NewGuid();

        var calls = RequestPolicy.CallRegulars(match, [Organizer, Mert, Emre, can], Now);

        Assert.Equal([Mert, Emre], calls.Select(c => c.PlayerId));
        Assert.All(calls, c => Assert.Equal(
            (RequestType.Invitation, RequestStatus.Pending, (RequestSource?)RequestSource.Weekly), (c.Type, c.Status, c.Source)));
        Assert.Equal(
            [(NotificationType.WeeklyCall, Mert, (Guid?)Organizer), (NotificationType.WeeklyCall, Emre, Organizer)],
            match.TakeNotifications().Select(n => (n.Type, n.RecipientUserId, n.ActorUserId)));
    }

    [Fact]
    public void SayingYesIsSilent_SayingNoTellsTheOrganizer()
    {
        var match = OpenMatch();
        var calls = RequestPolicy.CallRegulars(match, [Mert, Emre], Now);
        match.TakeNotifications();

        RequestPolicy.Accept(match, calls[0], Mert, Now);
        Assert.True(match.IsParticipant(Mert));
        Assert.Empty(match.TakeNotifications());

        RequestPolicy.Reject(match, calls[1], Emre, Now);
        var no = Assert.Single(match.TakeNotifications());
        Assert.Equal((NotificationType.WeeklyDeclined, Organizer, (Guid?)Emre), (no.Type, no.RecipientUserId, no.ActorUserId));
    }

    [Fact]
    public void NobodyElseCanWriteTheWeeklySource()
    {
        var match = OpenMatch();

        Refused(() => RequestPolicy.Apply(match, Mert, [], Now, RequestSource.Weekly), DomainErrorKind.Validation, "request.source_reserved");
        Refused(() => RequestPolicy.Invite(match, Organizer, Mert, [], 0, Now, RequestSource.Weekly), DomainErrorKind.Validation, "request.source_reserved");
    }

    [Fact]
    public void SpotsAreHeldUntil48HoursBeforeTheStart()
    {
        Assert.True(WeeklyMatches.AreSpotsHeld(StartsAt, StartsAt.AddHours(-48) - Tick));
        Assert.False(WeeklyMatches.AreSpotsHeld(StartsAt, StartsAt.AddHours(-48)));
    }

    [Fact]
    public void OneDayBefore_TheRosterIsReminded_AndTheUnansweredAreAskedAgain_Once()
    {
        var match = OpenMatch();
        match.AddParticipant(Mert, Now);
        var dueAt = StartsAt.AddHours(-24);

        Assert.False(match.Remind([Emre], dueAt - Tick));
        Assert.True(match.Remind([Emre, Mert], dueAt));
        Assert.False(match.Remind([Emre], dueAt));

        Assert.Equal(
            [(NotificationType.MatchReminder, Organizer, (Guid?)null), (NotificationType.MatchReminder, Mert, null), (NotificationType.WeeklyCallReminder, Emre, Organizer)],
            match.TakeNotifications().Select(n => (n.Type, n.RecipientUserId, n.ActorUserId)));
    }

    [Fact]
    public void AFullMatchDoesNotAskAgain()
    {
        var match = OpenMatch(capacity: 2, externalPlayerCount: 1);

        Assert.True(match.Remind([Emre], StartsAt.AddHours(-1)));

        Assert.DoesNotContain(match.TakeNotifications(), n => n.Type == NotificationType.WeeklyCallReminder);
    }

    [Fact]
    public void NoReminderForACancelledStartedOrLateCreatedMatch()
    {
        var cancelled = OpenMatch();
        cancelled.Cancel(Organizer, Now);
        var createdLate = Match.Create(Organizer, 1, MatchType.Mixed, StartsAt, 14, 0, null, StartsAt.AddHours(-24) + Tick);

        Assert.False(cancelled.Remind([], StartsAt.AddHours(-1)));
        Assert.False(OpenMatch().Remind([], StartsAt));
        Assert.False(createdLate.Remind([], StartsAt.AddHours(-1)));
    }
}
