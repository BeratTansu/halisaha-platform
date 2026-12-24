using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Friends;

/// <summary><c>{ userId, displayName, position, since }</c>: arkadaş listesinde bir kişi ("Ad S.").</summary>
public sealed record FriendResponse(Guid UserId, string DisplayName, Position Position, DateTimeOffset Since)
{
    /// <summary>Dilim 29: <c>{ color, number }</c>; seçilmediyse <c>null</c>.</summary>
    public Me.JerseyResponse? Jersey { get; init; }

    public static FriendResponse From(FriendResult result) => new(result.UserId, result.DisplayName, result.Position, result.Since) { Jersey = Me.JerseyResponse.From(result.Jersey) };
}

/// <summary>
/// <c>{ userId, displayName, since, hidden, position, secondaryPosition, side, matches, mvps, level }</c>. <c>hidden</c> ise
/// yalnızca ad ve tarih dolu ("Bu profil gizli"). <c>level</c> boş = "Henüz belli değil" (3 puandan önce); 1–5 tam sayı.
/// </summary>
public sealed record FriendProfileResponse(
    Guid UserId,
    string DisplayName,
    DateTimeOffset Since,
    bool Hidden,
    Position? Position,
    Position? SecondaryPosition,
    PlayingSide? Side,
    int? Matches,
    int? Mvps,
    int? Level)
{
    /// <summary>Dilim 30: onaylanmış toplam gol ve asist; profil gizliyse boş.</summary>
    public int? Goals { get; init; }

    public int? Assists { get; init; }

    /// <summary>Dilim 29: <c>{ color, number }</c>; seçilmediyse <c>null</c>.</summary>
    public Me.JerseyResponse? Jersey { get; init; }

    public static FriendProfileResponse From(FriendProfileResult result) => new(
        result.UserId, result.DisplayName, result.Since, result.Details is null,
        result.Details?.Position, result.Details?.SecondaryPosition, result.Details?.Side,
        result.Details?.Matches, result.Details?.Mvps, result.Details?.Level)
    {
        Jersey = Me.JerseyResponse.From(result.Jersey),
        Goals = result.Details?.Goals,
        Assists = result.Details?.Assists,
    };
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

/// <summary><c>{ userId, displayName, blockedAt }</c>: "Engellediklerim"de bir kişi.</summary>
public sealed record BlockedPlayerResponse(Guid UserId, string DisplayName, DateTimeOffset BlockedAt)
{
    public static BlockedPlayerResponse From(BlockedPlayerResult result) => new(result.UserId, result.DisplayName, result.BlockedAt);
}

/// <summary><c>{ userId }</c>: engellenecek oyuncu.</summary>
public sealed record BlockPlayerRequest(Guid UserId);

/// <summary><c>{ userId, reason, note }</c>: sebep <c>Harassment</c>, <c>FakeAccount</c>, <c>NoShow</c>, <c>Other</c>; not isteğe bağlı (280).</summary>
public sealed record ReportPlayerRequest(Guid UserId, ReportReason Reason, string? Note);

/// <summary>
/// Admin listesinde bir bildirim (B7). Parti 2: <c>reportedOpenReports</c> (bildirilen hakkındaki açık bildirim sayısı) ve
/// <c>reportedSuspended</c>.
/// </summary>
public sealed record AdminReportResponse(
    Guid Id, string? ReporterName, Guid ReportedId, string ReportedName, ReportReason Reason, string? Note,
    DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt, int ReportedOpenReports, bool ReportedSuspended, string? MessageText)
{
    public static AdminReportResponse From(AdminReportResult r) =>
        new(r.Id, r.ReporterName, r.ReportedId, r.ReportedName, r.Reason, r.Note, r.CreatedAt, r.ReviewedAt, r.ReportedOpenReports, r.ReportedSuspended, r.MessageText);
}

/// <summary><c>{ reason, note }</c>: kadro kartından bildir (Parti 2).</summary>
public sealed record ReportParticipantRequest(ReportReason Reason, string? Note);

/// <summary>
/// <c>{ displayName, becameFriends }</c>: kadro kartından istek (Parti 2). Kişinin Id'si dönmez; arkadaş olduysanız kadro yeniden
/// okunduğunda satırda <c>friendId</c> gelir.
/// </summary>
public sealed record SendFriendRequestToParticipantResponse(string DisplayName, bool BecameFriends);
