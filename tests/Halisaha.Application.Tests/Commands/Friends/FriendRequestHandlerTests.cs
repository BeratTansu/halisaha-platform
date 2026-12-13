using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Players;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Commands.Friends;

/// <summary>
/// Dilim 26: istek handler'larının sırası. Kod ve "kendin" kilitten önce (transaction açılmaz); çift kilidi transaction'ın ilk
/// işi; kilitlenemeyen kendi profili 403, karşı taraf 404.
/// </summary>
public class FriendRequestHandlerTests
{
    private static readonly Guid Ahmet = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Mert = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private readonly CallLog _log = new();
    private readonly FakeUserQueries _users = new();
    private readonly FakeFriendStore _friends;
    private readonly SendFriendRequestHandler _send;

    public FriendRequestHandlerTests()
    {
        _friends = new FakeFriendStore(_log);
        _friends.Players.UnionWith([Ahmet, Mert]);
        _users.PlayersByCode["MERT2222"] = new PlayerLookupResult(Mert, "Mert K.", Position.Forward);
        _users.PlayersByCode["AHMT3333"] = new PlayerLookupResult(Ahmet, "Ahmet Y.", Position.Goalkeeper);
        _send = new SendFriendRequestHandler(_users, _friends, new FakeUnitOfWork(_log), new FixedTimeProvider(Now));
    }

    [Fact]
    public async Task Send_LocksFirstInsideTheTransaction_ThenAddsTheRequest()
    {
        var result = await _send.HandleAsync(new SendFriendRequestCommand(Ahmet, "hs-mert-2222"), CancellationToken.None);

        Assert.Equal(["uow.begin", "friends.lock", "uow.commit"], _log.Calls);
        var request = Assert.Single(_friends.Requests);
        Assert.Equal((request.Id, Mert, "Mert K.", false), (result.RequestId!.Value, result.PlayerId, result.DisplayName, result.BecameFriends));
    }

    [Theory]
    [InlineData("abc", "player.invalid_code")]
    [InlineData("HS-ZZZZ-ZZZZ", "player.not_found")]
    [InlineData("AHMT3333", "friend.self")]
    public async Task Send_CodeProblems_NeverOpenATransaction(string code, string expected)
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => _send.HandleAsync(new SendFriendRequestCommand(Ahmet, code), CancellationToken.None));

        Assert.Equal(expected, error.Code);
        Assert.Empty(_log.Calls);
    }

    [Fact]
    public async Task Send_WithoutOwnProfile_Is403_AndToADeletedPlayer_Is404()
    {
        _friends.Players.Remove(Ahmet);
        Assert.Equal("profile.required",
            (await Assert.ThrowsAsync<DomainException>(() => _send.HandleAsync(new SendFriendRequestCommand(Ahmet, "MERT2222"), CancellationToken.None))).Code);

        _friends.Players.Add(Ahmet);
        _friends.Players.Remove(Mert);
        Assert.Equal("player.not_found",
            (await Assert.ThrowsAsync<DomainException>(() => _send.HandleAsync(new SendFriendRequestCommand(Ahmet, "MERT2222"), CancellationToken.None))).Code);
        Assert.Empty(_friends.Requests);
    }

    [Fact]
    public async Task Respond_ToSomeoneElsesRequest_Is404_WithoutATransaction()
    {
        await _send.HandleAsync(new SendFriendRequestCommand(Ahmet, "MERT2222"), CancellationToken.None);
        var before = _log.Calls.Count;
        var respond = new RespondToFriendRequestHandler(_friends, _friends, new FakeUnitOfWork(_log), new FixedTimeProvider(Now));

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            respond.HandleAsync(new RespondToFriendRequestCommand(Ahmet, _friends.Requests[0].Id, Accept: true), CancellationToken.None));

        Assert.Equal("friend.request_not_found", error.Code);
        Assert.Equal(before, _log.Calls.Count);
    }
}
