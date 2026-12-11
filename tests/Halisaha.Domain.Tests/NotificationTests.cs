using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Dilim 21: hangi olay kime bildirim doğurur (21-3 B), kendi işin bildirilmez, başarısız komut bildirim doğurmaz, hesap silme
/// normal olaylardan geçer (21-4 A). Organizatör = TestData.Organizer ("Ahmet"), oyuncular Mert ve Emre.
/// </summary>
public class NotificationTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset Now = TestData.Now;
    private static readonly DateTimeOffset Later = Now.AddMinutes(5);

    private static (NotificationType Type, Guid To, Guid By) Single(Match match)
    {
        var notification = Assert.Single(match.TakeNotifications());
        Assert.Equal(match.Id, notification.MatchId);
        return (notification.Type, notification.RecipientUserId, notification.ActorUserId!.Value);
    }

    private static MatchRequest MertApplied(Match match)
    {
        var application = RequestPolicy.Apply(match, Mert, [], Now);
        match.TakeNotifications();
        return application;
    }

    private static MatchRequest MertInvited(Match match)
    {
        var invitation = RequestPolicy.Invite(match, Ahmet, Mert, [], 0, Now);
        match.TakeNotifications();
        return invitation;
    }

    [Fact]
    public void Applying_TellsTheOrganizer()
    {
        var match = TestData.OpenMatch();

        RequestPolicy.Apply(match, Mert, [], Now);

        Assert.Equal((NotificationType.ApplicationReceived, Ahmet, Mert), Single(match));
    }

    [Fact]
    public void Inviting_TellsThePlayer()
    {
        var match = TestData.OpenMatch();

        RequestPolicy.Invite(match, Ahmet, Mert, [], 0, Now);

        Assert.Equal((NotificationType.InvitationReceived, Mert, Ahmet), Single(match));
    }

    [Fact]
    public void AcceptingAnApplication_TellsTheApplicant()
    {
        var match = TestData.OpenMatch();
        var application = MertApplied(match);

        RequestPolicy.Accept(match, application, Ahmet, Later);

        Assert.Equal((NotificationType.ApplicationAccepted, Mert, Ahmet), Single(match));
    }

    [Fact]
    public void RejectingAnApplication_TellsTheApplicant()
    {
        var match = TestData.OpenMatch();
        var application = MertApplied(match);

        RequestPolicy.Reject(match, application, Ahmet, Later);

        Assert.Equal((NotificationType.ApplicationRejected, Mert, Ahmet), Single(match));
    }

    [Fact]
    public void AcceptingAnInvitation_TellsTheOrganizer()
    {
        var match = TestData.OpenMatch();
        var invitation = MertInvited(match);

        RequestPolicy.Accept(match, invitation, Mert, Later);

        Assert.Equal((NotificationType.InvitationAccepted, Ahmet, Mert), Single(match));
    }

    [Fact]
    public void RejectingAnInvitation_TellsTheOrganizer()
    {
        var match = TestData.OpenMatch();
        var invitation = MertInvited(match);

        RequestPolicy.Reject(match, invitation, Mert, Later);

        Assert.Equal((NotificationType.InvitationRejected, Ahmet, Mert), Single(match));
    }

    [Fact]
    public void WithdrawingAnApplication_TellsNobody()
    {
        var match = TestData.OpenMatch();
        var application = MertApplied(match);

        RequestPolicy.Withdraw(match, application, Mert, Later);

        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void RemovingFromTheRoster_TellsThePlayer()
    {
        var match = TestData.OpenMatch();
        var application = MertApplied(match);
        RequestPolicy.Accept(match, application, Ahmet, Now);
        match.TakeNotifications();

        RequestPolicy.RemoveFromRoster(match, application, Ahmet, Mert, Later);

        Assert.Equal((NotificationType.RemovedFromRoster, Mert, Ahmet), Single(match));
    }

    [Fact]
    public void LeavingTheMatch_TellsTheOrganizer()
    {
        var match = TestData.OpenMatch();
        match.AddParticipant(Mert, Now);

        match.Withdraw(Mert, Later);

        Assert.Equal((NotificationType.PlayerLeft, Ahmet, Mert), Single(match));
    }

    [Fact]
    public void Cancelling_TellsEveryoneOnTheRoster_ButNotTheOrganizer()
    {
        var match = TestData.OpenMatch();
        match.AddParticipant(Mert, Now);
        match.AddParticipant(Emre, Now);

        match.Cancel(Ahmet, Later);

        var notifications = match.TakeNotifications();
        Assert.Equal(new HashSet<Guid> { Mert, Emre }, notifications.Select(n => n.RecipientUserId).ToHashSet());
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, n => Assert.Equal((NotificationType.MatchCancelled, Ahmet, Later), (n.Type, n.ActorUserId, n.CreatedAt)));
    }

    [Fact]
    public void CancellingAMatchWithOnlyTheOrganizer_TellsNobody()
    {
        var match = TestData.OpenMatch();

        match.Cancel(Ahmet, Later);

        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void AFailedCommand_RaisesNothing_CheckBeforeChange()
    {
        var match = TestData.OpenMatch(capacity: 2, externalPlayerCount: 1); // organizatör + 1: dolu
        var application = MertApplied(match);

        Assert.Throws<DomainException>(() => RequestPolicy.Accept(match, application, Ahmet, Later)); // match.full

        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void TakeNotifications_HandsEachOneOutOnce()
    {
        var match = TestData.OpenMatch();
        RequestPolicy.Apply(match, Mert, [], Now);

        Assert.Single(match.TakeNotifications());
        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void ANotification_IsUnreadAndStampedWithTheEventTime()
    {
        var match = TestData.OpenMatch();

        RequestPolicy.Apply(match, Mert, [], Later);

        var notification = Assert.Single(match.TakeNotifications());
        Assert.Equal((Later, (DateTimeOffset?)null), (notification.CreatedAt, notification.ReadAt));
        Assert.NotEqual(Guid.Empty, notification.Id);
    }

    [Fact]
    public void ANotificationToItsOwnActor_IsABug()
    {
        Assert.Throws<InvalidOperationException>(() => new Notification(Mert, NotificationType.PlayerLeft, Guid.NewGuid(), Mert, Now));
    }

    // ---- Hesap silme (21-4 A): ayrı tür yok, normal olaylar ----

    [Fact]
    public void DeletingAnAccount_TellsOthersThroughTheUsualEvents()
    {
        var hisOwn = Match.Create(Mert, venueId: 1, MatchType.Mixed, TestData.StartsAt, 14, 0, null, Now);
        hisOwn.AddParticipant(Emre, Now);
        var emresOnRoster = Match.Create(Emre, venueId: 1, MatchType.Mixed, TestData.StartsAt, 14, 0, null, Now);
        emresOnRoster.AddParticipant(Mert, Now);
        var emresInvited = Match.Create(Emre, venueId: 1, MatchType.Mixed, TestData.StartsAt, 14, 0, null, Now);
        var invitation = RequestPolicy.Invite(emresInvited, Emre, Mert, [], 0, Now);
        var ahmetsApplied = TestData.OpenMatch();
        var application = RequestPolicy.Apply(ahmetsApplied, Mert, [], Now);
        foreach (var match in new[] { hisOwn, emresOnRoster, emresInvited, ahmetsApplied })
        {
            match.TakeNotifications();
        }

        AccountDeletion.Apply(Mert, [hisOwn, emresOnRoster, emresInvited, ahmetsApplied], [invitation, application], Later);

        Assert.Equal((NotificationType.MatchCancelled, Emre, Mert), Single(hisOwn));
        Assert.Equal((NotificationType.PlayerLeft, Emre, Mert), Single(emresOnRoster));
        Assert.Equal((NotificationType.InvitationRejected, Emre, Mert), Single(emresInvited));
        Assert.Empty(ahmetsApplied.TakeNotifications()); // geri çekilen başvuru bildirilmez
    }
}
