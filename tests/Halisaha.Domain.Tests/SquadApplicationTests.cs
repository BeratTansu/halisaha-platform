using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Tests;

/// <summary>Karar 42, Paket 3: "topçu arıyoruz" ilanı ve takıma başvuru. Ahmet kaptan, Mert yardımcı; Kaan dışarıdan.</summary>
public class SquadApplicationTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly Guid Kaan = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly DateTimeOffset Now = TestData.Now;
    private static readonly ApplicantFacts Clean = new(0, 0, false, false);

    private readonly Squad squad = Seeking();

    private static Squad Seeking()
    {
        var squad = SquadTests.YurtSpor(Mert, Emre);
        squad.SetDeputy(Ahmet, Mert, true, Now);
        squad.SeekPlayers(Ahmet, PositionSet.Goalkeeper, Now);
        squad.TakeNotifications();
        return squad;
    }

    private static void Fails(string code, Action action) => Assert.Equal(code, Assert.Throws<DomainException>(action).Code);

    private (NotificationType, Guid, Guid?)[] Told() => [.. squad.TakeNotifications().Select(n => (n.Type, n.RecipientUserId, n.ActorUserId))];

    private SquadApplication Apply(ApplicantFacts? facts = null, DateTimeOffset? at = null, params SquadApplication[] before) =>
        SquadApplication.Send(squad, Kaan, before, facts ?? Clean, at ?? Now);

    [Fact]
    public void TheAd_IsOffUntilAManagerOpensIt_AndLasts30Days()
    {
        var quiet = SquadTests.YurtSpor(Mert, Emre);
        Assert.False(quiet.SeeksPlayersAt(Now));
        Fails("squad.not_manager", () => quiet.SeekPlayers(Emre, PositionSet.Any, Now));
        Fails("squad.not_found", () => quiet.SeekPlayers(Kaan, PositionSet.Any, Now));
        Fails("squad.invalid_positions", () => quiet.SeekPlayers(Ahmet, PositionSet.None, Now));
        Fails("squad.invalid_positions", () => quiet.SeekPlayers(Ahmet, (PositionSet)16, Now));

        Assert.True(squad.SeeksPlayersAt(Now.AddDays(30).AddMinutes(-1)));
        Assert.False(squad.SeeksPlayersAt(Now.AddDays(30)));
        Fails("squad.not_manager", () => squad.StopSeekingPlayers(Emre));
        squad.StopSeekingPlayers(Mert);
        Assert.False(squad.SeeksPlayersAt(Now));
    }

    [Fact]
    public void TheAd_ClosesWhenTheTeamIsFull_AndDoesNotReopenByItself()
    {
        while (!squad.IsFull)
        {
            squad.AddInvited(Guid.NewGuid(), 0, Now);
        }

        Assert.False(squad.SeeksPlayersAt(Now));
        Fails("squad.full", () => squad.SeekPlayers(Ahmet, PositionSet.Any, Now));
        squad.Leave(Emre, Now);
        Assert.False(squad.SeeksPlayersAt(Now));
    }

    [Fact]
    public void AnApplication_TellsTheManagers_AndAnyOfThemTakesThePlayerIn()
    {
        var application = Apply();
        Assert.Equal(
            [(NotificationType.SquadApplicationReceived, Ahmet, Kaan), (NotificationType.SquadApplicationReceived, Mert, Kaan)], Told());

        Fails("squad.not_manager", () => application.Accept(squad, Emre, 0, false, Now));
        Fails("squad.application_not_found", () => application.Accept(squad, Mert, 0, blocked: true, Now));
        Fails("squad.too_many_memberships", () => application.Accept(squad, Mert, Squad.MaxMemberships, false, Now));
        application.Accept(squad, Mert, 0, false, Now);

        Assert.Equal(SquadRole.Player, squad.MemberOf(Kaan)!.Role);
        Assert.Equal([(NotificationType.SquadApplicationAccepted, Kaan, (Guid?)Mert)], Told());
        application.Accept(squad, Ahmet, 0, false, Now); // araya bağlantı girdi: ikinci üyelik doğmaz
        Assert.Empty(Told());
    }

    [Fact]
    public void WithoutAnAd_OnlySomeoneWhoJustPlayedCanApply()
    {
        squad.StopSeekingPlayers(Ahmet);
        Fails("squad.not_seeking_players", () => Apply());
        Assert.NotNull(Apply(Clean with { PlayedRecently = true }));
    }

    [Fact]
    public void Apply_HasItsLimits()
    {
        Fails("squad.application_pending", () => Apply(before: Apply()));
        Fails("squad.too_many_applications", () => Apply(Clean with { Pending = 5 }));
        Assert.NotNull(Apply(Clean with { Pending = 4 }));
        Fails("squad.too_many_memberships", () => Apply(Clean with { Memberships = Squad.MaxMemberships }));
        Fails("squad.already_member", () => SquadApplication.Send(squad, Emre, [], Clean, Now));
    }

    [Fact]
    public void BlockedRemovedAndJustRejected_GetTheSameAnswer()
    {
        Fails("squad.application_unavailable", () => Apply(Clean with { Blocked = true }));

        var rejected = Apply();
        Told();
        rejected.Reject(squad, Mert, Now);
        Assert.Equal([(NotificationType.SquadApplicationRejected, Kaan, null)], Told());
        Fails("squad.application_unavailable", () => Apply(at: Now.AddDays(29), before: rejected));
        squad.SeekPlayers(Ahmet, PositionSet.Any, Now.AddDays(29));
        Assert.NotNull(Apply(at: Now.AddDays(30), before: rejected));

        squad.Remove(Ahmet, Emre, Now);
        Fails("squad.application_unavailable", () => SquadApplication.Send(squad, Emre, [], Clean, Now));
    }

    [Fact]
    public void AnApplication_Lapses_AndOnlyItsOwnerTakesItBack()
    {
        var application = Apply();
        Fails("squad.application_not_found", () => application.Withdraw(Emre, Now));
        application.Withdraw(Kaan, Now.AddDays(14).AddMinutes(-1));
        Fails("squad.application_not_found", () => application.Withdraw(Kaan, Now.AddDays(14)));
        Fails("squad.application_not_found", () => application.Accept(squad, Ahmet, 0, false, Now.AddDays(14)));
        Fails("squad.application_not_found", () => application.Reject(squad, Ahmet, Now.AddDays(14)));
        Assert.NotNull(Apply(at: Now.AddDays(14), before: application));
    }
}
