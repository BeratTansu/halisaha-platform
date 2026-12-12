using Halisaha.Application.Queries.Notifications;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Notifications;

/// <summary>
/// <c>{ id, type, matchId, actorName, matchStartsAt, venueName, createdAt, isRead }</c>. <c>type</c> metin
/// (ApplicationAccepted, MatchCancelled…); Türkçe cümleyi istemci kurar.
/// </summary>
public sealed record NotificationResponse(
    Guid Id,
    NotificationType Type,
    Guid MatchId,
    string? ActorName,
    DateTimeOffset MatchStartsAt,
    string VenueName,
    DateTimeOffset CreatedAt,
    bool IsRead)
{
    public static NotificationResponse From(NotificationResult result) =>
        new(result.Id, result.Type, result.MatchId, result.ActorName, result.MatchStartsAt, result.VenueName, result.CreatedAt, result.IsRead);
}

/// <summary><c>{ count }</c>: zil rozetindeki sayı.</summary>
public sealed record UnreadCountResponse(int Count);

/// <summary><c>{ upTo }</c>: listede gösterilen en yeni bildirimin zamanı; boş ya da gövdesiz = şu an.</summary>
public sealed record MarkNotificationsReadRequest(DateTimeOffset? UpTo);
