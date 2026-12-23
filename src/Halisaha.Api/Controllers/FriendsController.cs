using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Friends;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Friends;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Arkadaşlarım ve arkadaşlık istekleri (Dilim 26). Erişim: giriş gerekir (fallback policy); herkes yalnızca kendi
/// arkadaşlarını ve kendi isteklerini görür, kimlik token'dan. Başkasının isteği ya da arkadaşlığı 404 (403 değil): var olup
/// olmadığı sızmaz. Engel ile 30 günlük bekleme aynı 409'u verir (A7).
/// </summary>
[ApiController]
[Route("api/me")]
public sealed class FriendsController : ControllerBase
{
    /// <summary>200: arkadaşlarım, ada göre ("Ad S." + birinci pozisyon). Profili olmayan için boş. 401 token yok.</summary>
    [HttpGet("friends")]
    [ProducesResponseType<IReadOnlyList<FriendResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<FriendResponse>>> List(
        [FromServices] ListFriendsHandler handler, CancellationToken cancellationToken)
    {
        var friends = await handler.HandleAsync(new ListFriendsQuery(User.GetActorId()), cancellationToken);
        return Ok(friends.Select(FriendResponse.From).ToList());
    }

    /// <summary>
    /// Arkadaşlar arasında sıralama (Dilim 30): <c>?by=Goals</c> (varsayılan) ya da <c>Assists</c>. Ben ve profili arkadaşlarına açık
    /// arkadaşlarım; yalnızca onaylanmış değerler. 403 <c>profile.required</c>.
    /// </summary>
    [HttpGet("friends/ranking")]
    [ProducesResponseType<IReadOnlyList<Contracts.Me.RankedPlayerResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<Contracts.Me.RankedPlayerResponse>>> Ranking(
        [FromQuery] Application.Queries.Stats.RankBy? by, [FromServices] Application.Queries.Stats.RankFriendsHandler handler,
        CancellationToken cancellationToken) =>
        Ok((await handler.HandleAsync(new Application.Queries.Stats.RankFriendsQuery(User.GetActorId(), by), cancellationToken))
            .Select(Contracts.Me.RankedPlayerResponse.From).ToList());

    /// <summary>
    /// 200: arkadaşın profili (A6): pozisyonlar, taraf, maç ve MVP sayısı, seviye (3 puandan sonra tam sayı). Gizlediyse yalnızca ad
    /// (<c>hidden</c>). 404 <c>friend.not_found</c> arkadaşın değil (kim olduğu sızmaz).
    /// </summary>
    [HttpGet("friends/{friendId:guid}")]
    [ProducesResponseType<FriendProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FriendProfileResponse>> Profile(
        Guid friendId, [FromServices] GetFriendProfileHandler handler, CancellationToken cancellationToken)
    {
        var profile = await handler.HandleAsync(new GetFriendProfileQuery(User.GetActorId(), friendId), cancellationToken);
        return Ok(FriendProfileResponse.From(profile));
    }

    /// <summary>204: arkadaşlıktan çıktın (karşı tarafa söylenmez). 404 <c>friend.not_found</c> arkadaşın değil.</summary>
    [HttpDelete("friends/{friendId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Remove(Guid friendId, [FromServices] RemoveFriendHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RemoveFriendCommand(User.GetActorId(), friendId), cancellationToken);
        return NoContent();
    }

    /// <summary>200: engellediklerim, en yeni üstte ("Ad S.").</summary>
    [HttpGet("blocks")]
    [ProducesResponseType<IReadOnlyList<BlockedPlayerResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<BlockedPlayerResponse>>> Blocks(
        [FromServices] ListBlocksHandler handler, CancellationToken cancellationToken)
    {
        var blocks = await handler.HandleAsync(new ListBlocksQuery(User.GetActorId()), cancellationToken);
        return Ok(blocks.Select(BlockedPlayerResponse.From).ToList());
    }

    /// <summary>
    /// 204: engellendi (A7, B4). Arkadaşlık biter, iki yöndeki açık istekler ve aranızdaki bekleyen maç davetleri kapanır; kimseye
    /// bildirim gitmez. Tekrar engellemek zararsız. 400 <c>block.self</c>; 403 <c>profile.required</c>; 404 <c>player.not_found</c>.
    /// </summary>
    [HttpPost("blocks")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Block(BlockPlayerRequest request, [FromServices] BlockPlayerHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new BlockPlayerCommand(User.GetActorId(), request.UserId), cancellationToken);
        return NoContent();
    }

    /// <summary>204: engel kalktı (arkadaşlık geri gelmez, B8). Engel yoksa da 204.</summary>
    [HttpDelete("blocks/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Unblock(Guid userId, [FromServices] UnblockPlayerHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UnblockPlayerCommand(User.GetActorId(), userId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// 200 <c>{ incoming, outgoing }</c>: gelen açık istekler; gönderdiklerin (açık ya da 7 gündür "Sonuçlanmadı"). En yeni üstte.
    /// </summary>
    [HttpGet("friend-requests")]
    [ProducesResponseType<FriendRequestsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<FriendRequestsResponse>> Requests(
        [FromServices] ListFriendRequestsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListFriendRequestsQuery(User.GetActorId()), cancellationToken);
        return Ok(FriendRequestsResponse.From(result));
    }

    /// <summary>
    /// Koda istek: 201 istek gönderildi; 200 karşı taraf zaten istemişti, arkadaş oldunuz (<c>becameFriends</c>). 400
    /// <c>player.invalid_code</c>, <c>friend.self</c>; 403 <c>profile.required</c>; 404 <c>player.not_found</c>; 409
    /// <c>friend.already_friends</c>, <c>friend.request_pending</c>, <c>friend.request_unavailable</c>, <c>friend.limit_reached</c>;
    /// 429 <c>friend.too_many_requests</c> (kişi başına saatte 20) ya da IP başına dakikada 20 (kod araması kotası).
    /// </summary>
    [HttpPost("friend-requests")]
    [EnableRateLimiting(PlayerCodeRateLimiting.PolicyName)]
    [ProducesResponseType<SendFriendRequestResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<SendFriendRequestResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<SendFriendRequestResponse>> Send(
        SendFriendRequestRequest request, [FromServices] SendFriendRequestHandler handler, CancellationToken cancellationToken)
    {
        var result = SendFriendRequestResponse.From(
            await handler.HandleAsync(new SendFriendRequestCommand(User.GetActorId(), request.Code), cancellationToken));
        return result.BecameFriends ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>204: kabul edildi, arkadaşsınız (gönderene bildirim). 404 <c>friend.request_not_found</c>; 409 <c>friend.limit_reached</c>.</summary>
    [HttpPost("friend-requests/{requestId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Accept(Guid requestId, [FromServices] RespondToFriendRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RespondToFriendRequestCommand(User.GetActorId(), requestId, Accept: true), cancellationToken);
        return NoContent();
    }

    /// <summary>204: reddedildi (gönderene söylenmez, B2). 404 <c>friend.request_not_found</c>.</summary>
    [HttpPost("friend-requests/{requestId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Reject(Guid requestId, [FromServices] RespondToFriendRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RespondToFriendRequestCommand(User.GetActorId(), requestId, Accept: false), cancellationToken);
        return NoContent();
    }

    /// <summary>204: isteğini geri çektin (bekleme yok). 404 <c>friend.request_not_found</c> (senin açık isteğin değil).</summary>
    [HttpPost("friend-requests/{requestId:guid}/withdraw")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Withdraw(Guid requestId, [FromServices] WithdrawFriendRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new WithdrawFriendRequestCommand(User.GetActorId(), requestId), cancellationToken);
        return NoContent();
    }
}
