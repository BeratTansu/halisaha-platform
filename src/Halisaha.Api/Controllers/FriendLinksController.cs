using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Friends;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Friends;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Arkadaş davet bağlantısı (Dilim 26, A3 + B1). Sahibinin uçları (<c>/api/me/friend-link</c>) giriş ister. Bağlantıyı açanın
/// uçları: önizleme girişsiz (kayıt olmadan önce de "Ahmet Y. seni ekliyor" görünsün), kabul giriş ister ve bir dokunuştur.
/// Geçersiz, süresi dolmuş, iptal edilmiş ve engelli bağlantı aynı 404'ü verir (A7).
/// </summary>
[ApiController]
public sealed class FriendLinksController : ControllerBase
{
    /// <summary>200 <c>{ token, expiresAt, joinedCount }</c>: etkin bağlantın. 204 yok ya da süresi doldu. 401 token yok.</summary>
    [HttpGet("api/me/friend-link")]
    [ProducesResponseType<FriendLinkResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<FriendLinkResponse>> Mine([FromServices] GetMyFriendLinkHandler handler, CancellationToken cancellationToken)
    {
        var link = await handler.HandleAsync(new GetMyFriendLinkQuery(User.GetActorId()), cancellationToken);
        return link is null ? NoContent() : Ok(FriendLinkResponse.From(link));
    }

    /// <summary>201: yeni bağlantı (7 gün); eskisi artık çalışmaz. 403 <c>profile.required</c>.</summary>
    [HttpPost("api/me/friend-link")]
    [ProducesResponseType<FriendLinkResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<FriendLinkResponse>> Create([FromServices] CreateFriendLinkHandler handler, CancellationToken cancellationToken)
    {
        var link = await handler.HandleAsync(new CreateFriendLinkCommand(User.GetActorId()), cancellationToken);
        return StatusCode(StatusCodes.Status201Created, FriendLinkResponse.From(link));
    }

    /// <summary>204: bağlantın iptal edildi (yoksa da 204).</summary>
    [HttpDelete("api/me/friend-link")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Revoke([FromServices] RevokeFriendLinkHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RevokeFriendLinkCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// 200 <c>{ ownerName, expiresAt }</c>. Girişsiz. 404 <c>friend.link_invalid</c>; 429 IP başına dakikada 20.
    /// Giriş yapmış ve sahibiyle arasında engel olan da 404 alır.
    /// </summary>
    [HttpGet("api/friend-links/{token}")]
    [AllowAnonymous]
    [EnableRateLimiting(FriendLinkRateLimiting.PolicyName)]
    [ProducesResponseType<FriendLinkPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<FriendLinkPreviewResponse>> Preview(
        string token, [FromServices] PreviewFriendLinkHandler handler, CancellationToken cancellationToken)
    {
        Guid? viewer = User.Identity?.IsAuthenticated == true ? User.GetActorId() : null;
        var preview = await handler.HandleAsync(new PreviewFriendLinkQuery(token, viewer), cancellationToken);
        return Ok(new FriendLinkPreviewResponse(preview.OwnerName, preview.ExpiresAt));
    }

    /// <summary>
    /// 200 <c>{ friendId, displayName, alreadyFriends }</c>: arkadaş oldunuz (sahibine bildirim) ya da zaten arkadaştınız.
    /// 400 <c>friend.self</c>; 403 <c>profile.required</c>; 404 <c>friend.link_invalid</c>; 409 <c>friend.limit_reached</c>; 429.
    /// </summary>
    [HttpPost("api/friend-links/{token}/accept")]
    [EnableRateLimiting(FriendLinkRateLimiting.PolicyName)]
    [ProducesResponseType<AcceptFriendLinkResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AcceptFriendLinkResponse>> Accept(
        string token, [FromServices] AcceptFriendLinkHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new AcceptFriendLinkCommand(User.GetActorId(), token), cancellationToken);
        return Ok(AcceptFriendLinkResponse.From(result));
    }
}
