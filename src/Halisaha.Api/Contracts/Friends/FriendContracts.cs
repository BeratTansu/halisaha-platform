using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Friends;

/// <summary><c>{ userId, displayName, position, since }</c>: arkadaş listesinde bir kişi ("Ad S.").</summary>
public sealed record FriendResponse(Guid UserId, string DisplayName, Position Position, DateTimeOffset Since)
{
    public static FriendResponse From(FriendResult result) => new(result.UserId, result.DisplayName, result.Position, result.Since);
}

/// <summary><c>{ code }</c>: arkadaş eklenecek oyuncunun kodu.</summary>
public sealed record SendFriendRequestRequest(string? Code);

/// <summary>
/// <c>{ requestId, playerId, displayName, becameFriends }</c>. <c>becameFriends</c>: karşı taraf sana zaten istek atmıştı, artık
/// arkadaşsınız (<c>requestId</c> boş).
/// </summary>
public sealed record SendFriendRequestResponse(Guid? RequestId, Guid PlayerId, string DisplayName, bool BecameFriends)
{
    public static SendFriendRequestResponse From(SendFriendRequestResult result) =>
        new(result.RequestId, result.PlayerId, result.DisplayName, result.BecameFriends);
}

public sealed record IncomingFriendRequestResponse(Guid Id, Guid SenderId, string SenderName, Position SenderPosition, DateTimeOffset SentAt);

/// <summary><c>state</c>: <c>Pending</c> (cevap bekliyor, geri çekilebilir) ya da <c>Unresolved</c> ("Sonuçlanmadı", B2).</summary>
public sealed record OutgoingFriendRequestResponse(
    Guid Id, Guid RecipientId, string RecipientName, Position RecipientPosition, DateTimeOffset SentAt, OutgoingRequestState State);

/// <summary><c>{ incoming: [...], outgoing: [...] }</c>.</summary>
public sealed record FriendRequestsResponse(IReadOnlyList<IncomingFriendRequestResponse> Incoming, IReadOnlyList<OutgoingFriendRequestResponse> Outgoing)
{
    public static FriendRequestsResponse From(FriendRequestsResult result) => new(
        result.Incoming.Select(r => new IncomingFriendRequestResponse(r.Id, r.SenderId, r.SenderName, r.SenderPosition, r.SentAt)).ToList(),
        result.Outgoing.Select(r => new OutgoingFriendRequestResponse(r.Id, r.RecipientId, r.RecipientName, r.RecipientPosition, r.SentAt, r.State)).ToList());
}

/// <summary><c>{ token, expiresAt, joinedCount }</c>: paylaşılacak bağlantının belirteci (adres: <c>/f/{token}</c>).</summary>
public sealed record FriendLinkResponse(string Token, DateTimeOffset ExpiresAt, int JoinedCount)
{
    public static FriendLinkResponse From(MyFriendLinkResult result) => new(result.Token, result.ExpiresAt, result.JoinedCount);
}

/// <summary><c>{ ownerName, expiresAt }</c>: bağlantı sayfasında "Ahmet Y. seni arkadaş olarak ekliyor". Sahibinin Id'si çıkmaz.</summary>
public sealed record FriendLinkPreviewResponse(string OwnerName, DateTimeOffset ExpiresAt);

/// <summary><c>{ friendId, displayName, alreadyFriends }</c>.</summary>
public sealed record AcceptFriendLinkResponse(Guid FriendId, string DisplayName, bool AlreadyFriends)
{
    public static AcceptFriendLinkResponse From(AcceptFriendLinkResult result) => new(result.FriendId, result.DisplayName, result.AlreadyFriends);
}
