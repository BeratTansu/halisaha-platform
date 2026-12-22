using FluentValidation;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Queries.Players;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Commands.Requests;

/// <summary>
/// Davet (Dilim 10): kişi kilitten önce bulunur (birlikte oynadıklarım ya da kod), sonra oyuncunun profil kilidi (Dilim 28) → maç
/// kilidi → geçmiş → bekleyen davet sayısı → RequestPolicy.Invite → ekle.
/// </summary>
public class InviteToMatchHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("b0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("b0000000-0000-4000-8000-000000000002");
    private static readonly Guid Emre = Guid.Parse("b0000000-0000-4000-8000-000000000003");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchRequestRepository _requests;
    private readonly FakePlayerProfileRepository _profiles;
    private readonly FakeUserQueries _users = new();
    private readonly FakeTeammateQueries _teammates = new();
    private readonly Match _match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), 4, 1, null, Now.AddDays(-1)); // 2 boş yer

    public InviteToMatchHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork) { Stored = _match };
        _requests = new FakeMatchRequestRepository(_log, _unitOfWork);
        _profiles = new FakePlayerProfileRepository(_log, _unitOfWork);
        foreach (var player in new[] { Ahmet, Mert, Emre })
        {
            _profiles.Stored[player] = new PlayerProfile(player, Position.Forward, districtId: 34);
        }

        _teammates.PlayedTogether.Add((Ahmet, Mert));
        _users.PlayersByCode["EMRE2345"] = new PlayerLookupResult(Emre, "Emre K.", Position.Defender);
    }

    [Fact]
    public async Task ByTeammateId_TheInvitationIsAdded_AfterTheProfileAndTheMatchLock_AndAfterCountingPendingInvitations()
    {
        var id = await Handle(new InviteToMatchCommand(Ahmet, _match.Id, Mert, null));

        var invitation = Assert.Single(_requests.Added);
        Assert.Equal((id, Mert, RequestType.Invitation), (invitation.Id, invitation.PlayerId, invitation.Type));
        Assert.Equal(
            ["uow.begin", "profiles.lock (in transaction)", "matches.lock (in transaction)", "requests.history (in transaction)", "requests.count_invitations (in transaction)",
             "requests.add (in transaction)", "uow.commit"],
            _log.Calls);
    }

    [Fact]
    public async Task ByCode_TheTypedCodeFindsThePlayer_EvenWithoutPlayingTogether()
    {
        await Handle(new InviteToMatchCommand(Ahmet, _match.Id, null, "hs-emre-2345"));

        Assert.Equal(Emre, Assert.Single(_requests.Added).PlayerId);
        Assert.Equal("EMRE2345", _users.ReceivedCode);
    }

    [Fact]
    public async Task ByIdOfSomeoneNeverPlayedWith_Is403_BeforeAnythingIsLocked()
    {
        var stranger = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, Emre, null)));
        var unknown = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, Guid.NewGuid(), null)));

        Assert.Equal(("invitation.not_teammate", "invitation.not_teammate"), (stranger.Code, unknown.Code)); // var olmayan da aynı cevap
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task BadCode400_UnknownCode404_BeforeAnythingIsLocked()
    {
        var bad = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, null, "emre")));
        var unknown = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, null, "HS-2222-2222")));

        Assert.Equal(("player.invalid_code", "player.not_found"), (bad.Code, unknown.Code));
        Assert.Empty(_log.Calls);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task BothOrNeither_Is400(bool withId, bool withCode)
    {
        await Assert.ThrowsAsync<ValidationException>(() =>
            Handle(new InviteToMatchCommand(Ahmet, _match.Id, withId ? Mert : null, withCode ? "HS-EMRE-2345" : null)));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task WhenPendingInvitationsFillTheFreeSpots_TheNextIs409_AndNothingIsAdded()
    {
        await Handle(new InviteToMatchCommand(Ahmet, _match.Id, Mert, null));
        await Handle(new InviteToMatchCommand(Ahmet, _match.Id, null, "EMRE2345"));
        var third = Guid.NewGuid();
        _teammates.PlayedTogether.Add((Ahmet, third));
        _profiles.Stored[third] = new PlayerProfile(third, Position.Forward, districtId: 34);

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, third, null)));

        Assert.Equal("invitation.limit_reached", exception.Code);
        Assert.Equal(2, _requests.Added.Count);
    }

    [Fact]
    public async Task ByAPlayer_Is403_TheOrganizerInvitingHimselfIs409_UnknownMatchIs404()
    {
        _teammates.PlayedTogether.Add((Mert, Emre));

        var byMert = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Mert, _match.Id, Emre, null)));
        var himself = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, Ahmet, null)));
        var unknown = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, Guid.NewGuid(), Mert, null)));

        Assert.Equal(("match.not_organizer", "match.already_participant", "match.not_found"), (byMert.Code, himself.Code, unknown.Code));
        Assert.Empty(_requests.Added);
    }

    [Fact]
    public async Task ASuspendedTeammate_CannotBeInvitedById_404()
    {
        // Parti 2: Mert askıda; birlikte oynadıkları liste onu zaten göstermez, eski bir ekrandan gelen Id de işlemez.
        _teammates.PlayedTogether.Add((Ahmet, Mert));
        SuspensionPolicy.Suspend(_profiles.Stored[Mert], Emre, "Sahte hesap.", [], Now);

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, Mert, null)));

        Assert.Equal((DomainErrorKind.NotFound, "player.not_found"), (exception.Kind, exception.Code));
        Assert.Empty(_requests.Added);
    }

    [Fact]
    public async Task ABlockedTeammate_Is409_AfterTheProfileLock_AndBeforeTheMatchLock()
    {
        Friends.Blocks.Add((Mert, Ahmet));

        var exception = await Assert.ThrowsAsync<DomainException>(() => Handle(new InviteToMatchCommand(Ahmet, _match.Id, Mert, null)));

        Assert.Equal("invitation.unavailable", exception.Code);
        Assert.Equal(["uow.begin", "profiles.lock (in transaction)", "uow.rollback"], _log.Calls);
    }

    [Theory]
    [InlineData(RequestSource.Pool, false)] // B6: havuz daveti Id ile
    [InlineData(RequestSource.Suggestion, true)]
    [InlineData(null, true)]
    public async Task ByCode_ThePoolSource_IsNotAllowed(RequestSource? source, bool allowed)
    {
        var command = new InviteToMatchCommand(Ahmet, _match.Id, null, "EMRE2345", source);

        var result = await new InviteToMatchCommandValidator().ValidateAsync(command);

        Assert.Equal(allowed, result.IsValid);
        Assert.All(result.Errors, e => Assert.Equal("Source", e.PropertyName));
    }

    /// <summary>Dilim 26: arkadaşlık ve engel; varsayılan boş (kimse arkadaş değil, engel yok).</summary>
    private FakeFriendStore Friends { get; } = new(new CallLog());

    private Task<Guid> Handle(InviteToMatchCommand command) =>
        new InviteToMatchHandler(new InviteToMatchCommandValidator(), _users, _teammates, Friends, new FakeSuggestionQueries(), new FakePoolQueries(), _profiles, _matches, _requests, _unitOfWork, new FixedTimeProvider(Now))
            .HandleAsync(command, CancellationToken.None);
}
