using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 17, K7–K9: Mert hesabını silerken başlamamış açık maçlardaki izleri; geçmişe dokunulmaz.</summary>
public class AccountDeletionTests
{
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly DateTimeOffset Now = TestData.Now;

    private static Match OrganizedBy(Guid organizer) =>
        Match.Create(organizer, venueId: 1, MatchType.Mixed, TestData.StartsAt, 14, 0, null, Now);

    [Fact]
    public void HisOwnUpcomingMatch_IsCancelled()
    {
        var mine = OrganizedBy(Mert);
        mine.AddParticipant(Emre, Now);

        AccountDeletion.Apply(Mert, [mine], [], Now);

        Assert.Equal(MatchStatus.Cancelled, mine.Status);
    }

    [Fact]
    public void AMatchHeIsOnTheRosterOf_HeLeaves_AndTheSpotIsFree()
    {
        var emres = OrganizedBy(Emre);
        emres.AddParticipant(Mert, Now);
        var missing = emres.MissingPlayers;

        AccountDeletion.Apply(Mert, [emres], [], Now);

        Assert.False(emres.IsParticipant(Mert));
        Assert.Equal(missing + 1, emres.MissingPlayers);
        Assert.Equal(MatchStatus.Open, emres.Status);
    }

    [Fact]
    public void TheOutcome_CountsCancelledAndLeftMatches_NotThePastOnes() // Parti 2: askı önizlemesi ve sonucu bunu gösterir
    {
        var mine = OrganizedBy(Mert);
        var emres = OrganizedBy(Emre);
        emres.AddParticipant(Mert, Now);
        var other = OrganizedBy(TestData.Organizer);
        other.AddParticipant(Mert, Now);
        var later = TestData.StartsAt.AddMinutes(1); // hepsi başladı: hiçbirine dokunulmaz

        Assert.Equal(new AccountDeletionOutcome(0, 0), AccountDeletion.Apply(Mert, [mine, emres, other], [], later));
        Assert.Equal(new AccountDeletionOutcome(1, 2), AccountDeletion.Apply(Mert, [mine, emres, other], [], Now));
    }

    [Fact]
    public void PendingApplication_IsWithdrawn_PendingInvitation_IsRejected()
    {
        var first = OrganizedBy(Emre);
        var second = OrganizedBy(TestData.Organizer);
        var application = RequestPolicy.Apply(first, Mert, [], Now);
        var invitation = RequestPolicy.Invite(second, TestData.Organizer, Mert, [], 0, Now);

        AccountDeletion.Apply(Mert, [first, second], [application, invitation], Now);

        Assert.Equal((RequestStatus.Withdrawn, RequestStatus.Rejected), (application.Status, invitation.Status));
    }

    [Fact]
    public void StartedMatches_AreLeftAsTheyAre()
    {
        var mine = OrganizedBy(Mert);
        var emres = OrganizedBy(Emre);
        emres.AddParticipant(Mert, Now);
        var started = TestData.StartsAt.AddMinutes(5);

        AccountDeletion.Apply(Mert, [mine, emres], [], started);

        Assert.Equal((MatchStatus.Open, true), (mine.Status, emres.IsParticipant(Mert)));
    }

    [Fact]
    public void CompletedOrCancelledMatches_AreHistory_AndUntouched()
    {
        var completed = OrganizedBy(Emre);
        completed.AddParticipant(Mert, Now);
        completed.Complete(Emre, TestData.CompletedAt);
        var cancelled = OrganizedBy(Mert);
        cancelled.Cancel(Mert, Now);

        AccountDeletion.Apply(Mert, [completed, cancelled], [], TestData.CompletedAt.AddHours(1));

        Assert.True(completed.IsParticipant(Mert));
        Assert.Equal(MatchStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public void ARequestThatIsNoLongerPending_IsSkipped()
    {
        var emres = OrganizedBy(Emre);
        var application = RequestPolicy.Apply(emres, Mert, [], Now);
        RequestPolicy.Accept(emres, application, Emre, Now); // arada kabul edildi

        AccountDeletion.Apply(Mert, [emres], [application], Now);

        Assert.Equal(RequestStatus.Accepted, application.Status);
        Assert.False(emres.IsParticipant(Mert)); // ama artık kadroda olduğu için ayrılır
    }

    [Fact]
    public void SomeoneElsesRequest_IsAProgrammingError()
    {
        var emres = OrganizedBy(Emre);
        var others = RequestPolicy.Apply(emres, TestData.Organizer, [], Now);

        Assert.Throws<ArgumentException>(() => AccountDeletion.Apply(Mert, [emres], [others], Now));
    }

    [Fact]
    public void Profile_MarkDeleted_DropsTheCode_AndHappensOnce()
    {
        var profile = new PlayerProfile(Mert, Position.Forward, 34023);

        profile.MarkDeleted(Now);

        Assert.Equal(((string?)null, (DateTimeOffset?)Now, true), (profile.Code, profile.DeletedAt, profile.IsDeleted));
        Assert.Equal("profile.deleted", Assert.Throws<DomainException>(() => profile.MarkDeleted(Now)).Code);
        Assert.Equal("profile.deleted", Assert.Throws<DomainException>(() => profile.Update(Position.Goalkeeper, PlayingSide.Any, null, 34023)).Code);
    }
}
