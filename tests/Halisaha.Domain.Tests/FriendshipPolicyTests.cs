using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Dilim 26: arkadaşlık kuralları. Ahmet istek gönderir, Mert alır; Emre üçüncü kişi. Sıra: kendin → engel → arkadaş mı → karşı
/// istek → açık istek → 30 gün → saatlik sınır → 500 sınırı.
/// </summary>
public class FriendshipPolicyTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset Now = TestData.Now;

    private static FriendPair Empty => new(null, false, []);

    private static FriendRequest Sent(Guid from, Guid to, DateTimeOffset at) =>
        FriendshipPolicy.Send(from, to, Empty, 0, 0, 0, at).Created!;

    private static FriendRequest Rejected(Guid from, Guid to, DateTimeOffset sentAt, DateTimeOffset rejectedAt)
    {
        var request = Sent(from, to, sentAt);
        FriendshipPolicy.Reject(request, to, rejectedAt);
        return request;
    }

    private static DomainException Fails(Action action) => Assert.Throws<DomainException>(action);

    [Fact]
    public void Send_CreatesAPendingRequest_AndTellsTheRecipient()
    {
        var outcome = FriendshipPolicy.Send(Ahmet, Mert, Empty, 0, 0, 0, Now);

        var request = outcome.Created!;
        Assert.Null(outcome.Friendship);
        Assert.Empty(outcome.Removed);
        Assert.Equal((Ahmet, Mert, FriendRequestStatus.Pending, Now), (request.SenderId, request.RecipientId, request.Status, request.CreatedAt));
        var notification = Assert.Single(request.TakeNotifications());
        Assert.Equal((NotificationType.FriendRequestReceived, Mert, (Guid?)Ahmet, (Guid?)null),
            (notification.Type, notification.RecipientUserId, notification.ActorUserId, notification.MatchId));
        Assert.Empty(request.TakeNotifications());
    }

    [Fact]
    public void Send_ToYourself_IsRejected() =>
        Assert.Equal("friend.self", Fails(() => FriendshipPolicy.Send(Ahmet, Ahmet, Empty, 0, 0, 0, Now)).Code);

    [Fact]
    public void Send_WhenEitherBlocked_SaysOnlyUnavailable() =>
        Assert.Equal("friend.request_unavailable",
            Fails(() => FriendshipPolicy.Send(Ahmet, Mert, new FriendPair(null, true, []), 0, 0, 0, Now)).Code);

    [Fact]
    public void Send_ToAFriend_IsAConflict()
    {
        var friendship = FriendshipPolicy.Accept(Sent(Mert, Ahmet, Now), Ahmet, Empty, 0, 0, Now);

        Assert.Equal("friend.already_friends",
            Fails(() => FriendshipPolicy.Send(Ahmet, Mert, new FriendPair(friendship, false, []), 0, 0, 0, Now)).Code);
    }

    [Fact]
    public void Send_WhenTheOtherAlreadyAsked_MakesYouFriends_AndTellsHim()
    {
        var mertsRequest = Sent(Mert, Ahmet, Now);
        mertsRequest.TakeNotifications();

        var outcome = FriendshipPolicy.Send(Ahmet, Mert, new FriendPair(null, false, [mertsRequest]), 3, 4, 0, Now.AddHours(1));

        Assert.Null(outcome.Created);
        var friendship = outcome.Friendship!;
        Assert.True(friendship.Involves(Ahmet) && friendship.Involves(Mert));
        Assert.Equal(FriendshipSource.Code, friendship.Source);
        Assert.Equal([mertsRequest], outcome.Removed);
        var notification = Assert.Single(friendship.TakeNotifications());
        Assert.Equal((NotificationType.FriendRequestAccepted, Mert, (Guid?)Ahmet), (notification.Type, notification.RecipientUserId, notification.ActorUserId));
    }

    [Fact]
    public void Send_WhenTheOthersRequestExpired_IsANewRequest()
    {
        var oldRequest = Sent(Mert, Ahmet, Now);
        var later = Now + FriendshipPolicy.RequestLifetime;

        var outcome = FriendshipPolicy.Send(Ahmet, Mert, new FriendPair(null, false, [oldRequest]), 0, 0, 0, later);

        Assert.NotNull(outcome.Created);
        Assert.Null(outcome.Friendship);
    }

    [Fact]
    public void Send_Twice_IsAConflict() =>
        Assert.Equal("friend.request_pending",
            Fails(() => FriendshipPolicy.Send(Ahmet, Mert, new FriendPair(null, false, [Sent(Ahmet, Mert, Now)]), 0, 0, 0, Now.AddDays(1))).Code);

    [Fact]
    public void Send_WithinThirtyDaysOfARejection_SaysOnlyUnavailable()
    {
        var rejectedAt = Now.AddDays(1);
        var rejected = Rejected(Ahmet, Mert, Now, rejectedAt);
        var pair = new FriendPair(null, false, [rejected]);

        Assert.Equal("friend.request_unavailable",
            Fails(() => FriendshipPolicy.Send(Ahmet, Mert, pair, 0, 0, 0, rejectedAt + FriendshipPolicy.Cooldown - TimeSpan.FromMinutes(1))).Code);

        var outcome = FriendshipPolicy.Send(Ahmet, Mert, pair, 0, 0, 0, rejectedAt + FriendshipPolicy.Cooldown);
        Assert.NotNull(outcome.Created);
        Assert.Equal([rejected], outcome.Removed);
    }

    [Fact]
    public void Send_AfterAnUnansweredRequestExpired_WaitsThirtyDaysToo()
    {
        var unanswered = Sent(Ahmet, Mert, Now);
        var expiredAt = Now + FriendshipPolicy.RequestLifetime;
        var pair = new FriendPair(null, false, [unanswered]);

        Assert.Equal("friend.request_unavailable", Fails(() => FriendshipPolicy.Send(Ahmet, Mert, pair, 0, 0, 0, expiredAt.AddDays(29))).Code);
        Assert.Equal([unanswered], FriendshipPolicy.Send(Ahmet, Mert, pair, 0, 0, 0, expiredAt.AddDays(30)).Removed);
    }

    [Fact]
    public void Send_RejectionByMert_DoesNotStopMertFromAsking()
    {
        // Ret, reddedenin değil isteği gönderenin beklemesidir.
        var rejected = Rejected(Ahmet, Mert, Now, Now.AddDays(1));

        var outcome = FriendshipPolicy.Send(Mert, Ahmet, new FriendPair(null, false, [rejected]), 0, 0, 0, Now.AddDays(2));

        Assert.NotNull(outcome.Created);
        Assert.Empty(outcome.Removed);
    }

    [Theory]
    [InlineData(FriendshipPolicy.MaxRequestsPerHour - 1, true)]
    [InlineData(FriendshipPolicy.MaxRequestsPerHour, false)]
    public void Send_HourlyLimit(int sentLastHour, bool allowed)
    {
        if (allowed)
        {
            Assert.NotNull(FriendshipPolicy.Send(Ahmet, Mert, Empty, 0, 0, sentLastHour, Now).Created);
        }
        else
        {
            Assert.Equal("friend.too_many_requests", Fails(() => FriendshipPolicy.Send(Ahmet, Mert, Empty, 0, 0, sentLastHour, Now)).Code);
        }
    }

    [Theory]
    [InlineData(FriendshipPolicy.MaxFriends, 0)]
    [InlineData(0, FriendshipPolicy.MaxFriends)]
    public void Send_WhenEitherSideIsFull_IsAConflict(int senderFriends, int recipientFriends) =>
        Assert.Equal("friend.limit_reached",
            Fails(() => FriendshipPolicy.Send(Ahmet, Mert, Empty, senderFriends, recipientFriends, 0, Now)).Code);

    [Fact]
    public void Send_WithARequestOfAnotherPair_IsABug() =>
        Assert.Throws<ArgumentException>(() =>
            FriendshipPolicy.Send(Ahmet, Mert, new FriendPair(null, false, [Sent(Emre, Mert, Now)]), 0, 0, 0, Now));

    [Fact]
    public void Accept_ByTheRecipient_MakesFriends_AndTellsTheSender()
    {
        var request = Sent(Ahmet, Mert, Now);

        var friendship = FriendshipPolicy.Accept(request, Mert, new FriendPair(null, false, [request]), 0, 0, Now.AddHours(2));

        Assert.Equal(Now.AddHours(2), friendship.CreatedAt);
        Assert.Equal(Mert, friendship.OtherOf(Ahmet));
        var notification = Assert.Single(friendship.TakeNotifications());
        Assert.Equal((NotificationType.FriendRequestAccepted, Ahmet, (Guid?)Mert, (Guid?)null),
            (notification.Type, notification.RecipientUserId, notification.ActorUserId, notification.MatchId));
    }

    [Fact]
    public void Accept_BySomeoneElse_OrAfterExpiry_OrAfterRejection_IsNotFound()
    {
        var request = Sent(Ahmet, Mert, Now);
        var pair = new FriendPair(null, false, [request]);

        Assert.Equal("friend.request_not_found", Fails(() => FriendshipPolicy.Accept(request, Ahmet, pair, 0, 0, Now)).Code);
        Assert.Equal("friend.request_not_found", Fails(() => FriendshipPolicy.Accept(request, Emre, pair, 0, 0, Now)).Code);
        Assert.Equal("friend.request_not_found",
            Fails(() => FriendshipPolicy.Accept(request, Mert, pair, 0, 0, Now + FriendshipPolicy.RequestLifetime)).Code);

        FriendshipPolicy.Reject(request, Mert, Now.AddHours(1));
        Assert.Equal("friend.request_not_found", Fails(() => FriendshipPolicy.Accept(request, Mert, pair, 0, 0, Now.AddHours(2))).Code);
    }

    [Fact]
    public void Accept_WhenBlockedMeanwhile_IsNotFound_AndWhenFull_IsAConflict()
    {
        var request = Sent(Ahmet, Mert, Now);

        Assert.Equal("friend.request_not_found", Fails(() => FriendshipPolicy.Accept(request, Mert, new FriendPair(null, true, [request]), 0, 0, Now)).Code);
        Assert.Equal("friend.limit_reached",
            Fails(() => FriendshipPolicy.Accept(request, Mert, new FriendPair(null, false, [request]), FriendshipPolicy.MaxFriends, 0, Now)).Code);
    }

    [Fact]
    public void Reject_IsSilent_AndClosesTheRequestAtThatMoment()
    {
        var request = Sent(Ahmet, Mert, Now);
        request.TakeNotifications();

        FriendshipPolicy.Reject(request, Mert, Now.AddDays(3));

        Assert.Equal(FriendRequestStatus.Rejected, request.Status);
        Assert.Equal(Now.AddDays(3), request.ClosedAt(Now.AddDays(4)));
        Assert.Empty(request.TakeNotifications());
        Assert.Equal("friend.request_not_found", Fails(() => FriendshipPolicy.Reject(request, Mert, Now.AddDays(4))).Code);
    }

    [Fact]
    public void Withdraw_OnlyTheSender_OnlyWhileOpen()
    {
        var request = Sent(Ahmet, Mert, Now);

        FriendshipPolicy.EnsureCanWithdraw(request, Ahmet, Now.AddDays(1));
        Assert.Equal("friend.request_not_found", Fails(() => FriendshipPolicy.EnsureCanWithdraw(request, Mert, Now)).Code);
        // Süresi dolmuş isteği geri çekmek 30 günlük beklemeyi atlatırdı.
        Assert.Equal("friend.request_not_found",
            Fails(() => FriendshipPolicy.EnsureCanWithdraw(request, Ahmet, Now + FriendshipPolicy.RequestLifetime)).Code);
    }

    [Fact]
    public void VisibleToSender_WhileOpen_AndSevenDaysAfterItClosed()
    {
        var rejected = Rejected(Ahmet, Mert, Now, Now.AddDays(1));
        var open = Sent(Ahmet, Emre, Now);

        Assert.True(FriendshipPolicy.IsVisibleToSender(open, Now.AddDays(89)));
        Assert.True(FriendshipPolicy.IsVisibleToSender(rejected, Now.AddDays(1) + FriendshipPolicy.ClosedVisibleFor - TimeSpan.FromMinutes(1)));
        Assert.False(FriendshipPolicy.IsVisibleToSender(rejected, Now.AddDays(1) + FriendshipPolicy.ClosedVisibleFor));
        Assert.True(FriendshipPolicy.IsVisibleToSender(open, Now + FriendshipPolicy.RequestLifetime + TimeSpan.FromDays(6)));
        Assert.False(FriendshipPolicy.IsVisibleToSender(open, Now + FriendshipPolicy.RequestLifetime + FriendshipPolicy.ClosedVisibleFor));
    }

    [Fact]
    public void Obsolete_OnlyAfterTheCooldown()
    {
        var rejected = Rejected(Ahmet, Mert, Now, Now);
        var open = Sent(Ahmet, Emre, Now);

        Assert.False(FriendshipPolicy.IsObsolete(open, Now.AddDays(100)));
        Assert.True(FriendshipPolicy.IsObsolete(open, Now + FriendshipPolicy.RequestLifetime + FriendshipPolicy.Cooldown));
        Assert.False(FriendshipPolicy.IsObsolete(rejected, Now.AddDays(29)));
        Assert.True(FriendshipPolicy.IsObsolete(rejected, Now.AddDays(30)));
    }

    [Fact]
    public void JoinByLink_MakesFriends_CountsTheJoin_AndTellsTheOwner()
    {
        var link = new FriendLink(Ahmet, Now);

        var friendship = FriendshipPolicy.JoinByLink(link, Mert, Empty, 0, 0, Now.AddDays(1))!;

        Assert.Equal(FriendshipSource.Link, friendship.Source);
        Assert.Equal(1, link.JoinedCount);
        var notification = Assert.Single(friendship.TakeNotifications());
        Assert.Equal((NotificationType.FriendLinkJoined, Ahmet, (Guid?)Mert), (notification.Type, notification.RecipientUserId, notification.ActorUserId));
    }

    [Fact]
    public void JoinByLink_AlreadyFriends_IsHarmless()
    {
        var link = new FriendLink(Ahmet, Now);
        var friendship = FriendshipPolicy.JoinByLink(link, Mert, Empty, 0, 0, Now)!;

        Assert.Null(FriendshipPolicy.JoinByLink(link, Mert, new FriendPair(friendship, false, []), 1, 1, Now));
        Assert.Equal(1, link.JoinedCount);
    }

    [Fact]
    public void JoinByLink_IgnoresTheCooldown()
    {
        var rejected = Rejected(Ahmet, Mert, Now, Now);

        Assert.NotNull(FriendshipPolicy.JoinByLink(new FriendLink(Ahmet, Now), Mert, new FriendPair(null, false, [rejected]), 0, 0, Now.AddDays(1)));
    }

    [Fact]
    public void JoinByLink_ExpiredRevokedOrBlocked_LooksTheSame()
    {
        var link = new FriendLink(Ahmet, Now);

        Assert.Equal("friend.link_invalid", Fails(() => FriendshipPolicy.JoinByLink(link, Mert, Empty, 0, 0, Now + FriendLink.Lifetime)).Code);
        Assert.Equal("friend.link_invalid", Fails(() => FriendshipPolicy.JoinByLink(link, Mert, new FriendPair(null, true, []), 0, 0, Now)).Code);
        link.Revoke(Now.AddMinutes(1));
        Assert.Equal("friend.link_invalid", Fails(() => FriendshipPolicy.JoinByLink(link, Mert, Empty, 0, 0, Now.AddMinutes(2))).Code);
        Assert.Equal(0, link.JoinedCount);
    }

    [Fact]
    public void JoinByLink_OwnLink_IsSelf() =>
        Assert.Equal("friend.self", Fails(() => FriendshipPolicy.JoinByLink(new FriendLink(Ahmet, Now), Ahmet, Empty, 0, 0, Now)).Code);

    [Fact]
    public void Link_RevokeKeepsTheFirstMoment()
    {
        var link = new FriendLink(Ahmet, Now);
        link.Revoke(Now.AddMinutes(1));
        link.Revoke(Now.AddMinutes(2));

        Assert.Equal(Now.AddMinutes(1), link.RevokedAt);
        Assert.Equal(Now + FriendLink.Lifetime, link.ExpiresAt);
    }

    [Fact]
    public void Friendship_IsStoredInTextOrder_WhichIsPostgresOrder()
    {
        // CHECK ("UserAId" < "UserBId") veritabanında: sıra metin biçiminin sırası olmalı (PostgreSQL uuid'i böyle sıralar).
        var random = new Random(26);
        for (var i = 0; i < 1000; i++)
        {
            var bytes = new byte[32];
            random.NextBytes(bytes);
            var (x, y) = (new Guid(bytes.AsSpan(0, 16)), new Guid(bytes.AsSpan(16, 16)));

            var (a, b) = Friendship.Order(x, y);

            Assert.True(string.CompareOrdinal(a.ToString("N"), b.ToString("N")) < 0);
            Assert.Equal((a, b), Friendship.Order(y, x));
        }
    }

    [Fact]
    public void Block_EndsTheFriendship_AndRemovesOpenRequests_Silently()
    {
        var friendship = FriendshipPolicy.JoinByLink(new FriendLink(Ahmet, Now), Mert, Empty, 0, 0, Now)!;
        friendship.TakeNotifications();
        var open = Sent(Mert, Ahmet, Now);
        var rejected = Rejected(Ahmet, Mert, Now, Now);

        var outcome = FriendshipPolicy.Block(Ahmet, Mert, new FriendPair(friendship, false, [open, rejected]), alreadyBlockedByMe: false, Now);

        Assert.Equal((Ahmet, Mert, Now), (outcome.Created!.BlockerId, outcome.Created.BlockedId, outcome.Created.CreatedAt));
        Assert.Same(friendship, outcome.EndedFriendship);
        Assert.Equal([open], outcome.RemovedRequests);
        Assert.Empty(friendship.TakeNotifications());
    }

    [Fact]
    public void Block_Twice_AddsNoRow_AndYourselfIsRefused()
    {
        Assert.Null(FriendshipPolicy.Block(Ahmet, Mert, new FriendPair(null, true, []), alreadyBlockedByMe: true, Now).Created);
        // Karşı taraf seni engellemiş olsa da sen de engelleyebilirsin (iki ayrı satır).
        Assert.NotNull(FriendshipPolicy.Block(Ahmet, Mert, new FriendPair(null, true, []), alreadyBlockedByMe: false, Now).Created);
        Assert.Equal("block.self", Fails(() => FriendshipPolicy.Block(Ahmet, Ahmet, Empty, false, Now)).Code);
    }

    [Fact]
    public void WithdrawForBlock_ClosesOnlyAPendingInvitationBetweenThePair()
    {
        var match = TestData.OpenMatch();
        var invitation = RequestPolicy.Invite(match, Ahmet, Mert, [], 0, Now);
        var application = RequestPolicy.Apply(match, Emre, [], Now);
        match.TakeNotifications();

        RequestPolicy.WithdrawForBlock(match, invitation, Mert, Ahmet, Now.AddMinutes(1));

        Assert.Equal(RequestStatus.Withdrawn, invitation.Status);
        Assert.Empty(match.TakeNotifications());
        Assert.Throws<InvalidOperationException>(() => RequestPolicy.WithdrawForBlock(match, application, Ahmet, Mert, Now));
        RequestPolicy.WithdrawForBlock(match, application, Ahmet, Emre, Now); // davet değil: dokunulmaz
        Assert.Equal(RequestStatus.Pending, application.Status);
    }

    [Theory]
    [InlineData(5, 1.0, 2, null)]
    [InlineData(5, 1.0, 3, 3)]   // (3 + 15) / 6 = 3
    [InlineData(2, 5.0, 3, 4)]   // (15 + 6) / 6 = 3,5 → 4 (yarım yukarı)
    [InlineData(1, 1.0, 50, 1)]
    [InlineData(1, 4.0, 3, 3)]   // (12 + 3) / 6 = 2,5 → 3 (çifte yuvarlama 2 derdi)
    public void VisibleLevel_AfterThreeRatings_RoundedStrength(int skillLevel, double average, int count, int? expected) =>
        Assert.Equal(expected, FriendshipPolicy.VisibleLevel(skillLevel, average, count));

    [Fact]
    public void Notification_FriendTypesHaveNoMatch_OthersNeedOne()
    {
        Assert.Throws<ArgumentException>(() => new Notification(Mert, NotificationType.FriendRequestReceived, Guid.NewGuid(), Ahmet, Now));
        Assert.Throws<ArgumentException>(() => new Notification(Mert, NotificationType.ApplicationAccepted, null, Ahmet, Now));
        Assert.Null(new Notification(Mert, NotificationType.FriendLinkJoined, null, Ahmet, Now).MatchId);
    }
}
