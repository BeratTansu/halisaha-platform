using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Notifications;
using Halisaha.Application.Commands.Notifications;
using Halisaha.Application.Queries.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Bildirimlerim (Dilim 21). Erişim: giriş gerekir (fallback policy), herkes yalnızca kendi bildirimlerini görür ve okur;
/// filtre SQL'de alıcıdır (token'daki kullanıcı), istemciden Id alınmaz. Rate limit yok: kişinin kendi verisi, tek ucuz sorgu.
/// </summary>
[ApiController]
[Route("api/me/notifications")]
public sealed class NotificationsController : ControllerBase
{
    /// <summary>
    /// 200: son 30 günün bildirimleri, en yeni üstte, en fazla 50. Hiçbir şey yazmaz: okundu bilgisi
    /// <c>POST /api/me/notifications/read</c> ile. 401 token yok.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<NotificationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<NotificationResponse>>> List(
        [FromServices] ListNotificationsHandler handler, CancellationToken cancellationToken)
    {
        var notifications = await handler.HandleAsync(new ListNotificationsQuery(User.GetActorId()), cancellationToken);
        return Ok(notifications.Select(NotificationResponse.From).ToList());
    }

    /// <summary>
    /// 200 <c>{ count, friendRequests, messages }</c>: okunmamış bildirim sayısı (son 30 gün) (Dilim 26) bana gelen açık arkadaşlık
    /// isteği ve (Dilim 32) okunmamış mesaj.
    /// 401 token yok.
    /// </summary>
    [HttpGet("unread-count")]
    [ProducesResponseType<UnreadCountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UnreadCountResponse>> UnreadCount(
        [FromServices] CountUnreadNotificationsHandler handler, [FromServices] Halisaha.Application.Queries.Friends.CountOpenFriendRequestsHandler friendRequests,
        [FromServices] Halisaha.Application.Queries.Chat.CountUnreadMessagesHandler messages, CancellationToken cancellationToken)
    {
        var count = await handler.HandleAsync(new CountUnreadNotificationsQuery(User.GetActorId()), cancellationToken);
        var requests = await friendRequests.HandleAsync(new Halisaha.Application.Queries.Friends.CountOpenFriendRequestsQuery(User.GetActorId()), cancellationToken);
        var unreadMessages = await messages.HandleAsync(new Halisaha.Application.Queries.Chat.CountUnreadMessagesQuery(User.GetActorId()), cancellationToken);
        return Ok(new UnreadCountResponse(count, requests, unreadMessages));
    }

    /// <summary>
    /// 204: <c>upTo</c> ve öncesindeki bildirimlerim okundu (21-5 A). <c>upTo</c> boşsa ya da gelecekteyse şu an. Tekrar
    /// çağrılabilir. Gövde isteğe bağlı. 401 token yok.
    /// </summary>
    [HttpPost("read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> MarkRead(
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] MarkNotificationsReadRequest? request,
        [FromServices] MarkNotificationsReadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new MarkNotificationsReadCommand(User.GetActorId(), request?.UpTo), cancellationToken);
        return NoContent();
    }
}
