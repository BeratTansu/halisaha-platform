using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 16 (Karar 19 madde 8): organizatör kadrodan oyuncu çıkarır; çıkarılan yeniden başvuramaz, davet edilebilir.</summary>
public sealed class RemoveFromRosterTests
{
    private readonly Match _match = TestData.OpenMatch();
    private readonly MatchRequest _accepted;

    public RemoveFromRosterTests()
    {
        _accepted = RequestPolicy.Apply(_match, TestData.Mert, [], TestData.Now);
        RequestPolicy.Accept(_match, _accepted, TestData.Organizer, TestData.Now); // Mert kadroda
    }

    [Fact]
    public void TheOrganizer_RemovesMert_HisSpotFreesUp_AndHisRequestIsMarked()
    {
        var missingBefore = _match.MissingPlayers;

        RequestPolicy.RemoveFromRoster(_match, _accepted, TestData.Organizer, TestData.Mert, TestData.Now.AddHours(1));

        Assert.False(_match.IsParticipant(TestData.Mert));
        Assert.Equal(missingBefore + 1, _match.MissingPlayers);
        Assert.Equal((RequestStatus.Removed, TestData.Now.AddHours(1)), (_accepted.Status, _accepted.ClosedAt));
    }

    [Fact]
    public void Afterwards_MertCannotApply_ButTheOrganizerCanInviteHim()
    {
        RequestPolicy.RemoveFromRoster(_match, _accepted, TestData.Organizer, TestData.Mert, TestData.Now);

        var apply = Assert.Throws<DomainException>(() => RequestPolicy.Apply(_match, TestData.Mert, [_accepted], TestData.Now));
        var invitation = RequestPolicy.Invite(_match, TestData.Organizer, TestData.Mert, [_accepted], pendingInvitations: 0, TestData.Now);

        Assert.Equal(("request.removed_before", DomainErrorKind.Conflict), (apply.Code, apply.Kind));
        Assert.Equal(RequestType.Invitation, invitation.Type);
    }

    [Fact]
    public void Order_Who_When_What()
    {
        var notOrganizer = Assert.Throws<DomainException>(() =>
            RequestPolicy.RemoveFromRoster(_match, null, TestData.Emre, TestData.Organizer, TestData.StartsAt));
        var started = Assert.Throws<DomainException>(() =>
            RequestPolicy.RemoveFromRoster(_match, null, TestData.Organizer, TestData.Organizer, TestData.StartsAt));
        var himself = Assert.Throws<DomainException>(() =>
            RequestPolicy.RemoveFromRoster(_match, null, TestData.Organizer, TestData.Organizer, TestData.Now));
        var notThere = Assert.Throws<DomainException>(() =>
            RequestPolicy.RemoveFromRoster(_match, null, TestData.Organizer, TestData.Emre, TestData.Now));

        Assert.Equal(
            [("match.not_organizer", DomainErrorKind.Forbidden), ("match.started", DomainErrorKind.Conflict),
             ("match.organizer_cannot_be_removed", DomainErrorKind.Conflict), ("match.participant_not_found", DomainErrorKind.NotFound)],
            new[] { notOrganizer, started, himself, notThere }.Select(e => (e.Code, e.Kind)));
        Assert.True(_match.IsParticipant(TestData.Mert));
        Assert.Equal(RequestStatus.Accepted, _accepted.Status);
    }

    [Fact]
    public void ACancelledMatch_KeepsItsRoster()
    {
        _match.Cancel(TestData.Organizer, TestData.Now);

        Assert.Equal("match.not_open", Assert.Throws<DomainException>(() =>
            RequestPolicy.RemoveFromRoster(_match, _accepted, TestData.Organizer, TestData.Mert, TestData.Now)).Code);
    }

    [Fact]
    public void AnotherPlayersRequest_IsAProgrammingError()
    {
        Assert.Throws<InvalidOperationException>(() =>
            RequestPolicy.RemoveFromRoster(_match, _accepted, TestData.Organizer, TestData.Emre, TestData.Now));
    }
}
