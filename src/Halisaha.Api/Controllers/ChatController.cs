using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Chat;
using Halisaha.Application.Commands.Chat;
using Halisaha.Application.Queries.Chat;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Sohbet (Dilim 32). Erişim: giriş gerekir; maç sohbeti yalnızca kadroya, birebir mesaj yalnızca arkadaşlara. Kim olduğu token'dan.
/// Yönetici sohbet okuyamaz; yalnızca bildirilen mesajın metnini görür. Hız sınırı kişi başına (dakikada 20), veritabanından.
/// </summary>
[ApiController]
[Route("api")]
public sealed class ChatController : ControllerBase
{
    /// <summary>Sohbetlerim: içinde mesaj olan maçlar ve arkadaşlar, yenisi üstte, okunmamış sayısıyla.</summary>
    [HttpGet("me/conversations")]
    [ProducesResponseType<IReadOnlyList<ConversationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ConversationResponse>>> Conversations(
        [FromServices] ListConversationsHandler handler, CancellationToken cancellationToken) =>
        Ok((await handler.HandleAsync(new ListConversationsQuery(User.GetActorId()), cancellationToken)).Select(ConversationResponse.From).ToList());

    /// <summary>Kadro sohbeti: son 50 mesaj; <c>?before=</c> daha eskisi. 403 <c>chat.not_on_roster</c>; 404 maç yok.</summary>
    [HttpGet("matches/{matchId:guid}/messages")]
    [ProducesResponseType<ChatThreadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatThreadResponse>> MatchChat(
        Guid matchId, [FromQuery] DateTimeOffset? before, [FromServices] GetMatchChatHandler handler, CancellationToken cancellationToken) =>
        ChatThreadResponse.From(await handler.HandleAsync(new GetMatchChatQuery(User.GetActorId(), matchId, before?.ToUniversalTime()), cancellationToken));

    /// <summary>
    /// Kadroya yaz. 201 <c>{ id }</c>. 400 <c>chat.empty</c>, <c>chat.too_long</c> (500); 403 <c>chat.not_on_roster</c>,
    /// <c>profile.required</c>; 404; 409 <c>chat.closed</c> (maçtan 7 gün sonra); 429 <c>chat.too_fast</c>.
    /// </summary>
    [HttpPost("matches/{matchId:guid}/messages")]
    [ProducesResponseType<MessageSentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MessageSentResponse>> SendToMatch(
        Guid matchId, SendMessageRequest request, [FromServices] SendMatchMessageHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new MessageSentResponse(
            await handler.HandleAsync(new SendMatchMessageCommand(User.GetActorId(), matchId, request.Text), cancellationToken)));

    /// <summary>Buraya kadar okudum. 204. 403 <c>chat.not_on_roster</c>; 404.</summary>
    [HttpPost("matches/{matchId:guid}/messages/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ReadMatchChat(
        Guid matchId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MarkChatReadRequest? request,
        [FromServices] MarkMatchChatReadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new MarkMatchChatReadCommand(User.GetActorId(), matchId, request?.UpTo), cancellationToken);
        return NoContent();
    }

    /// <summary>Arkadaşla konuşma: son 50 mesaj. Arkadaşın değilse 404 <c>friend.not_found</c>.</summary>
    [HttpGet("me/friends/{friendId:guid}/messages")]
    [ProducesResponseType<ChatThreadResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatThreadResponse>> DirectChat(
        Guid friendId, [FromQuery] DateTimeOffset? before, [FromServices] GetDirectChatHandler handler, CancellationToken cancellationToken) =>
        ChatThreadResponse.From(await handler.HandleAsync(new GetDirectChatQuery(User.GetActorId(), friendId, before?.ToUniversalTime()), cancellationToken));

    /// <summary>Arkadaşına yaz. 201 <c>{ id }</c>. 400, 403 <c>profile.required</c>, 404 <c>friend.not_found</c>, 429 <c>chat.too_fast</c>.</summary>
    [HttpPost("me/friends/{friendId:guid}/messages")]
    [ProducesResponseType<MessageSentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MessageSentResponse>> SendToFriend(
        Guid friendId, SendMessageRequest request, [FromServices] SendDirectMessageHandler handler, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, new MessageSentResponse(
            await handler.HandleAsync(new SendDirectMessageCommand(User.GetActorId(), friendId, request.Text), cancellationToken)));

    /// <summary>Bana gelenleri buraya kadar okudum. 204. İkinizin de ayarı açıksa gönderen "görüldü" bilgisini alır.</summary>
    [HttpPost("me/friends/{friendId:guid}/messages/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ReadDirectChat(
        Guid friendId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MarkChatReadRequest? request,
        [FromServices] MarkDirectChatReadHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new MarkDirectChatReadCommand(User.GetActorId(), friendId, request?.UpTo), cancellationToken);
        return NoContent();
    }

    /// <summary>Uygulamam bana şu ana kadar gönderilen mesajları aldı: yazanlarda iki gri tik. 204. "Görüldü" değildir.</summary>
    [HttpPost("me/messages/delivered")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Delivered([FromServices] MarkMessagesDeliveredHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new MarkMessagesDeliveredCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Kendi mesajımı sil: metin gider, yerinde "silindi" kalır. 204; tekrar silmek de 204. 404 <c>chat.message_not_found</c>: başkasının ya
    /// da artık göremediğin mesaj.
    /// </summary>
    [HttpDelete("messages/{messageId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        Guid messageId, [FromServices] DeleteMessageHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new DeleteMessageCommand(User.GetActorId(), messageId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Mesajı bildir: metni bildirime eklenir, gönderen engellenir. 204. 404 <c>chat.message_not_found</c> (göremediğin, silinmiş ya da kendi mesajın);
    /// gerisi oyuncu bildirmekle aynı (400, 403 <c>report.not_allowed</c>, 409 <c>report.already_open</c>, 429).
    /// </summary>
    [HttpPost("messages/{messageId:guid}/report")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Report(
        Guid messageId, ReportMessageRequest request, [FromServices] ReportMessageHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ReportMessageCommand(User.GetActorId(), messageId, request.Reason, request.Note), cancellationToken);
        return NoContent();
    }

    /// <summary>Mesajı yazanı engelle. 204. 404 <c>chat.message_not_found</c>.</summary>
    [HttpPost("messages/{messageId:guid}/block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> BlockSender(
        Guid messageId, [FromServices] BlockMessageSenderHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new BlockMessageSenderCommand(User.GetActorId(), messageId), cancellationToken);
        return NoContent();
    }
}
