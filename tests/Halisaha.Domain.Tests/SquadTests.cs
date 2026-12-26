using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Tests;

/// <summary>Karar 42: takım, roller, davet ve kişinin gitmesi. Ahmet kaptan (TestData.Organizer), Mert ve Emre üye.</summary>
public class SquadTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset Now = TestData.Now;

    internal static Squad YurtSpor(params Guid[] members)
    {
        var squad = Squad.Create(Ahmet, "Yurt Spor", 15, JerseyColor.White, Tempo.Competitive, 0, 0, Now);
        var link = new SquadLink(squad.Id, Now);
        for (var i = 0; i < members.Length; i++)
        {
            squad.JoinByLink(link, members[i], 0, blocked: false, Now.AddMinutes(i + 1));
        }

        squad.TakeNotifications();
        return squad;
    }

    private static void Fails(string code, Action action) => Assert.Equal(code, Assert.Throws<DomainException>(action).Code);

    private static (NotificationType, Guid, Guid?)[] Told(Squad squad) =>
        [.. squad.TakeNotifications().Select(n =>
        {
            Assert.Equal(((Guid?)squad.Id, (Guid?)null), (n.SquadId, n.MatchId));
            return (n.Type, n.RecipientUserId, n.ActorUserId);
        })];

    [Fact]
    public void TheFounder_IsTheCaptain_AndTheNameIsTidied()
    {
        var squad = Squad.Create(Ahmet, "  Yurt \t  Spor ", 15, JerseyColor.White, null, 0, 0, Now);

        Assert.Equal(("Yurt Spor", Ahmet), (squad.Name, squad.CaptainId));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData(null)]
    [InlineData("1234567890123456789012345")]
    public void TheName_Has3To24Characters(string? name) =>
        Fails("squad.invalid_name", () => Squad.Create(Ahmet, name, 15, JerseyColor.Red, null, 0, 0, Now));

    [Fact]
    public void Creating_IsLimited_ByMembershipsAndCaptaincies()
    {
        Fails("squad.too_many_memberships", () => Squad.Create(Ahmet, "Yurt Spor", 15, JerseyColor.Red, null, 10, 0, Now));
        Fails("squad.too_many_captaincies", () => Squad.Create(Ahmet, "Yurt Spor", 15, JerseyColor.Red, null, 9, 3, Now));
        Assert.NotNull(Squad.Create(Ahmet, "Yurt Spor", 15, JerseyColor.Red, null, 9, 2, Now));
    }

    [Theory]
    [InlineData(0, 1, 1, "squad.district_required")]
    [InlineData(15, 99, 1, "squad.invalid_color")]
    [InlineData(15, 1, 9, "squad.invalid_tempo")]
    public void InvalidValues_AreRefused(int district, int color, int tempo, string code) =>
        Fails(code, () => Squad.Create(Ahmet, "Yurt Spor", district, (JerseyColor)color, (Tempo)tempo, 0, 0, Now));

    // ---- Bağlantı ----

    [Fact]
    public void JoiningByLink_TellsEveryManager_AndASecondTouchChangesNothing()
    {
        var squad = YurtSpor(Mert);
        squad.SetDeputy(Ahmet, Mert, deputy: true, Now);
        squad.TakeNotifications();
        var link = new SquadLink(squad.Id, Now);

        Assert.True(squad.JoinByLink(link, Emre, 0, blocked: false, Now));
        Assert.False(squad.JoinByLink(link, Emre, 0, blocked: false, Now));

        Assert.Equal([(NotificationType.SquadMemberJoined, Ahmet, Emre), (NotificationType.SquadMemberJoined, Mert, Emre)], Told(squad));
        Assert.Equal((3, 1), (squad.Members.Count, link.JoinedCount));
    }

    [Fact]
    public void ALink_WorksForSevenDays_OnlyForItsTeam_AndNotForABlockedPlayer()
    {
        var squad = YurtSpor();
        var link = new SquadLink(squad.Id, Now);

        Fails("squad.link_invalid", () => squad.JoinByLink(link, Mert, 0, false, Now.AddDays(7)));
        Fails("squad.link_invalid", () => squad.JoinByLink(new SquadLink(Guid.NewGuid(), Now), Mert, 0, false, Now));
        Fails("squad.link_invalid", () => squad.JoinByLink(link, Mert, 0, blocked: true, Now));
        Assert.True(squad.JoinByLink(link, Mert, 9, false, Now.AddDays(7) - TestData.Tick));
        Fails("squad.too_many_memberships", () => squad.JoinByLink(link, Emre, 10, false, Now));
    }

    [Fact]
    public void ATeam_HasAtMost18Members()
    {
        var squad = YurtSpor([.. Enumerable.Range(0, 17).Select(_ => Guid.NewGuid())]);

        Assert.Equal((18, true), (squad.Members.Count, squad.IsFull));
        Fails("squad.full", () => squad.JoinByLink(new SquadLink(squad.Id, Now), Mert, 0, false, Now));
        Fails("squad.full", () => SquadInvitation.Send(squad, Ahmet, Mert, [], false, Now));
    }

    [Fact]
    public void ARemovedPlayer_ComesBackOnlyByInvitation()
    {
        var squad = YurtSpor(Mert);
        squad.Remove(Ahmet, Mert, Now);
        Assert.Equal([(NotificationType.SquadMemberRemoved, Mert, Ahmet)], Told(squad));
        Fails("squad.removed_before", () => squad.JoinByLink(new SquadLink(squad.Id, Now), Mert, 0, false, Now));

        SquadInvitation.Send(squad, Ahmet, Mert, [], false, Now).Accept(squad, Mert, 0, false, Now);

        Assert.NotNull(squad.MemberOf(Mert));
        Assert.Empty(squad.Removals);
    }

    // ---- Davet ----

    [Fact]
    public void AnInvitation_TellsThePlayer_AndAcceptingTellsTheInviter()
    {
        var squad = YurtSpor(Mert);
        squad.SetDeputy(Ahmet, Mert, true, Now);
        squad.TakeNotifications();

        var invitation = SquadInvitation.Send(squad, Mert, Emre, [], false, Now);
        invitation.Accept(squad, Emre, 0, false, Now);

        Assert.Equal(SquadRole.Player, squad.MemberOf(Emre)!.Role);
        Assert.Equal([(NotificationType.SquadInvitationReceived, Emre, Mert), (NotificationType.SquadInvitationAccepted, Mert, Emre)], Told(squad));
    }

    [Fact]
    public void OnlyAManager_Invites_AndAStrangerDoesNotEvenSeeTheTeam()
    {
        var squad = YurtSpor(Mert);

        Fails("squad.not_manager", () => SquadInvitation.Send(squad, Mert, Emre, [], false, Now));
        Fails("squad.not_found", () => SquadInvitation.Send(squad, Emre, Guid.NewGuid(), [], false, Now));
        Fails("squad.already_member", () => SquadInvitation.Send(squad, Ahmet, Mert, [], false, Now));
    }

    [Fact]
    public void AnInvitation_WaitsThirtyDays_AndARejectionBlocksForThirty()
    {
        var squad = YurtSpor();
        var first = SquadInvitation.Send(squad, Ahmet, Mert, [], false, Now);

        Fails("squad.invitation_pending", () => SquadInvitation.Send(squad, Ahmet, Mert, [first], false, Now.AddDays(30) - TestData.Tick));
        Fails("squad.invitation_not_found", () => first.Accept(squad, Mert, 0, false, Now.AddDays(30)));
        Assert.NotNull(SquadInvitation.Send(squad, Ahmet, Mert, [first], false, Now.AddDays(30)));

        first.Reject(Mert, Now.AddDays(1));
        Fails("squad.invitation_unavailable", () => SquadInvitation.Send(squad, Ahmet, Mert, [first], false, Now.AddDays(31) - TestData.Tick));
        Fails("squad.invitation_unavailable", () => SquadInvitation.Send(squad, Ahmet, Emre, [], blocked: true, Now)); // engel aynı cevabı verir
        Assert.NotNull(SquadInvitation.Send(squad, Ahmet, Mert, [first], false, Now.AddDays(31)));
    }

    [Fact]
    public void SomeoneElsesInvitation_DoesNotExist()
    {
        var squad = YurtSpor();
        var invitation = SquadInvitation.Send(squad, Ahmet, Mert, [], false, Now);

        Fails("squad.invitation_not_found", () => invitation.Accept(squad, Emre, 0, false, Now));
        Fails("squad.invitation_not_found", () => invitation.Reject(Emre, Now));
        Fails("squad.invitation_not_found", () => invitation.Accept(squad, Mert, 0, blocked: true, Now));
    }

    [Fact]
    public void AcceptingAfterJoiningByLink_DoesNotAddASecondMembership()
    {
        var squad = YurtSpor();
        var invitation = SquadInvitation.Send(squad, Ahmet, Mert, [], false, Now);
        squad.JoinByLink(new SquadLink(squad.Id, Now), Mert, 0, false, Now);

        invitation.Accept(squad, Mert, 0, false, Now);

        Assert.Equal(2, squad.Members.Count);
    }

    // ---- Roller ----

    [Fact]
    public void OnlyTheCaptain_ManagesPeopleAndTheTeam()
    {
        var squad = YurtSpor(Mert, Emre);
        squad.SetDeputy(Ahmet, Mert, true, Now);

        Fails("squad.not_captain", () => squad.Remove(Mert, Emre, Now));
        Fails("squad.not_captain", () => squad.SetDeputy(Mert, Emre, true, Now));
        Fails("squad.not_captain", () => squad.Transfer(Mert, Emre, 0, Now));
        Fails("squad.not_captain", () => squad.Edit(Mert, "Başka", 15, JerseyColor.Red, null));
        Fails("squad.not_captain", () => squad.Close(Mert, false, Now));
        squad.EnsureManager(Mert);
        Fails("squad.not_manager", () => squad.EnsureManager(Emre));
    }

    [Fact]
    public void AtMostTwoDeputies()
    {
        var third = Guid.NewGuid();
        var squad = YurtSpor(Mert, Emre, third);
        squad.SetDeputy(Ahmet, Mert, true, Now);
        squad.SetDeputy(Ahmet, Emre, true, Now);
        squad.SetDeputy(Ahmet, Emre, true, Now); // zaten yardımcı: ikinci haber yok

        Assert.Equal(2, Told(squad).Length);
        Fails("squad.too_many_deputies", () => squad.SetDeputy(Ahmet, third, true, Now));
        squad.SetDeputy(Ahmet, Mert, false, Now);
        squad.SetDeputy(Ahmet, third, true, Now);
        Assert.Equal([Ahmet, Emre, third], squad.Managers);
    }

    [Fact]
    public void TheCaptain_HandsOver_ThenMayLeave()
    {
        var squad = YurtSpor(Mert);
        Fails("squad.captain_cannot_leave", () => squad.Leave(Ahmet, Now));
        Fails("squad.captain_cannot_leave", () => squad.Remove(Ahmet, Ahmet, Now));
        Fails("squad.too_many_captaincies", () => squad.Transfer(Ahmet, Mert, 3, Now));

        squad.Transfer(Ahmet, Mert, 2, Now);

        Assert.Equal((Mert, SquadRole.Deputy), (squad.CaptainId, squad.MemberOf(Ahmet)!.Role));
        squad.Leave(Ahmet, Now);
        Assert.Equal([(NotificationType.SquadCaptaincyReceived, Mert, null), (NotificationType.SquadMemberLeft, Mert, Ahmet)], Told(squad));
    }

    [Fact]
    public void WhenBothDeputySeatsAreTaken_TheOldCaptainBecomesAPlayer()
    {
        var third = Guid.NewGuid();
        var squad = YurtSpor(Mert, Emre, third);
        squad.SetDeputy(Ahmet, Mert, true, Now);
        squad.SetDeputy(Ahmet, Emre, true, Now);

        squad.Transfer(Ahmet, third, 0, Now);

        Assert.Equal(SquadRole.Player, squad.MemberOf(Ahmet)!.Role);
        Assert.Equal(1, squad.Members.Count(m => m.Role == SquadRole.Captain));
    }

    // ---- Kapatma ----

    [Fact]
    public void AClosedTeam_TakesNoCommand_AndNeedsNoUpcomingMatchToClose()
    {
        var squad = YurtSpor(Mert);
        Fails("squad.has_upcoming_match", () => squad.Close(Ahmet, hasUpcomingMatch: true, Now));

        squad.Close(Ahmet, false, Now);

        Assert.Equal([(NotificationType.SquadClosed, Mert, Ahmet)], Told(squad));
        Fails("squad.not_found", () => squad.EnsureMember(Mert));
        Fails("squad.link_invalid", () => squad.JoinByLink(new SquadLink(squad.Id, Now), Emre, 0, false, Now));
        Fails("squad.not_found", () => squad.CloseByAdmin(Now));
    }

    [Fact]
    public void TheAdmin_ResetsAName_OrCloses_WithoutSayingWho()
    {
        var squad = YurtSpor(Mert);
        squad.ResetName(Now);
        Assert.Matches("^Takım [0-9]{5}$", squad.Name);
        Assert.Equal([(NotificationType.SquadNameReset, Ahmet, null)], Told(squad));

        squad.CloseByAdmin(Now);
        Assert.Equal([(NotificationType.SquadClosedByAdmin, Ahmet, null), (NotificationType.SquadClosedByAdmin, Mert, null)], Told(squad));
    }

    // ---- Kişinin gitmesi (42-8) ----

    [Fact]
    public void WhenTheCaptainsAccountGoes_TheOldestDeputyTakesOver_ThenTheOldestMember()
    {
        var third = Guid.NewGuid();
        var withDeputy = YurtSpor(Mert, Emre, third);
        withDeputy.SetDeputy(Ahmet, third, true, Now);
        withDeputy.SetDeputy(Ahmet, Emre, true, Now);
        withDeputy.TakeNotifications();
        withDeputy.Depart(Ahmet, new HashSet<Guid> { Mert, Emre, third }, keepMembership: false, Now);
        Assert.Equal((Emre, 3), (withDeputy.CaptainId, withDeputy.Members.Count)); // Emre üçüncüden önce katıldı
        Assert.Equal([(NotificationType.SquadCaptaincyReceived, Emre, null)], Told(withDeputy));

        var plain = YurtSpor(Mert, Emre);
        plain.Depart(Ahmet, new HashSet<Guid> { Emre }, keepMembership: false, Now); // Mert askıda
        Assert.Equal(Emre, plain.CaptainId);
    }

    [Fact]
    public void ASuspendedCaptain_KeepsTheMembership_NotTheCaptaincy()
    {
        var squad = YurtSpor(Mert);

        squad.Depart(Ahmet, new HashSet<Guid> { Mert }, keepMembership: true, Now);

        Assert.Equal((Mert, SquadRole.Player), (squad.CaptainId, squad.MemberOf(Ahmet)!.Role));
    }

    [Fact]
    public void WithNobodyLeft_TheTeamCloses()
    {
        var squad = YurtSpor(Mert);

        squad.Depart(Ahmet, new HashSet<Guid>(), keepMembership: true, Now);

        Assert.True(squad.IsClosed);
        Assert.Equal(Ahmet, squad.CaptainId);
    }

    [Fact]
    public void AMembersDeletedAccount_LeavesTheTeam_AndTheCaptainHears()
    {
        var squad = YurtSpor(Mert);

        squad.Depart(Mert, new HashSet<Guid> { Ahmet }, keepMembership: false, Now);

        Assert.Null(squad.MemberOf(Mert));
        Assert.Equal([(NotificationType.SquadMemberLeft, Ahmet, Mert)], Told(squad));
    }
}
