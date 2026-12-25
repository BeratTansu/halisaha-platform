using Halisaha.Application.Queries.Notifications;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Notifications;

/// <summary>
/// <c>{ id, type, matchId, actorName, matchStartsAt, venueName, createdAt, isRead, actorId }</c>. <c>type</c> metin
/// (ApplicationAccepted, MatchCancelled…); Türkçe cümleyi istemci kurar. Dilim 26: arkadaşlık olaylarında (FriendRequestReceived,
/// FriendRequestAccepted, FriendLinkJoined) maç alanları <c>null</c>, <c>actorId</c> dolu (arkadaşın profili); diğerlerinde
/// <c>actorId</c> <c>null</c>. Karar 42: takım olaylarında <c>squadId</c> ve <c>squadName</c> dolu.
/// </summary>
public sealed record NotificationResponse(
    Guid Id,
    NotificationType Type,
    Guid? MatchId,
    string? ActorName,
    DateTimeOffset? MatchStartsAt,
    string? VenueName,
    DateTimeOffset CreatedAt,
    bool IsRead,
    Guid? ActorId,
    Guid? SquadId,
    string? SquadName)
{
    public static NotificationResponse From(NotificationResult result) =>
        new(result.Id, result.Type, result.MatchId, result.ActorName, result.MatchStartsAt, result.VenueName, result.CreatedAt,
            result.IsRead, result.ActorId, result.SquadId, result.SquadName);
}

/// <summary>
/// <c>{ count, friendRequests, messages }</c>: zil rozetindeki sayı; Dilim 26: "Arkadaşlar" sekmesinin rozeti (bana gelen açık istek). Tek
/// istekte, çünkü istemci ikisini aynı dakikalık yenilemede sorar.
/// </summary>
public sealed record UnreadCountResponse(int Count, int FriendRequests, int Messages);

/// <summary><c>{ upTo }</c>: listede gösterilen en yeni bildirimin zamanı; boş ya da gövdesiz = şu an.</summary>
public sealed record MarkNotificationsReadRequest(DateTimeOffset? UpTo);
