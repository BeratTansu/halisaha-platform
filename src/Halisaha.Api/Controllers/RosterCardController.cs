using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Friends;
using Halisaha.Application.Commands.Friends;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Kadro kartı (Dilim 26 Parti 2, V3 B): kadrodaki biri başka bir satıra dokunur; arkadaşlık isteği gönderir, engeller ya da bildirir. Kişi Id'siyle
/// değil, bu maçtaki katılımıyla: kimin olduğunu sunucu bulur. Yalnızca aynı kadrodakiler; değilse 404 <c>participant.not_found</c>.
/// Giriş gerekir (fallback policy).
/// </summary>
[ApiController]
[Route("api/matches/{matchId:guid}/participants/{participationId:guid}")]
public sealed class RosterCardController : ControllerBase
{
    /// <summary>
    /// 201 istek gönderildi; 200 karşı taraf zaten istemişti, arkadaş oldunuz. 400 <c>friend.self</c>; 403 <c>profile.required</c>;
    /// 404 <c>participant.not_found</c>; 409 <c>friend.already_friends</c>, <c>friend.request_pending</c>,
    /// <c>friend.request_unavailable</c> (engel ya da 30 gün: ayırt edilmez), <c>friend.limit_reached</c>; 429
    /// <c>friend.too_many_requests</c> (saatte 20).
    /// </summary>
    [HttpPost("friend-request")]
    [ProducesResponseType<SendFriendRequestToParticipantResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<SendFriendRequestToParticipantResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<SendFriendRequestToParticipantResponse>> FriendRequest(
        Guid matchId, Guid participationId, [FromServices] SendFriendRequestToParticipantHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new SendFriendRequestToParticipantCommand(User.GetActorId(), matchId, participationId), cancellationToken);
        var body = new SendFriendRequestToParticipantResponse(result.DisplayName, result.BecameFriends);
        return result.BecameFriends ? Ok(body) : StatusCode(StatusCodes.Status201Created, body);
    }

    /// <summary>
    /// 204: engellendi (bildirimsiz; karşı taraf öğrenmez, aynı maçta oynamaya devam edersiniz). Tekrar engellemek zararsız. 400
    /// <c>block.self</c>; 403 <c>profile.required</c>; 404 <c>participant.not_found</c>.
    /// </summary>
    [HttpPost("block")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Block(
        Guid matchId, Guid participationId, [FromServices] BlockParticipantHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new BlockParticipantCommand(User.GetActorId(), matchId, participationId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// 204: bildirildi ve engellendi (bildirilen öğrenmez). 400 <c>report.self</c>, <c>report.invalid_reason</c>,
    /// <c>report.note_too_long</c>; 403 <c>report.not_allowed</c> (maç 30 günden eski) ya da <c>profile.required</c>; 404
    /// <c>participant.not_found</c>; 409 <c>report.already_open</c>; 429 <c>report.too_many</c> (günde 10).
    /// </summary>
    [HttpPost("report")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Report(
        Guid matchId, Guid participationId, ReportParticipantRequest request, [FromServices] ReportParticipantHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new ReportParticipantCommand(User.GetActorId(), matchId, participationId, request.Reason, request.Note), cancellationToken);
        return NoContent();
    }
}
