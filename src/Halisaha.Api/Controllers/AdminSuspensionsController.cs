using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Admin;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Admin;
using Halisaha.Application.Queries.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Askıya alma (Dilim 26 Parti 2). Hepsi yalnızca Admin rolü (diğerlerine 403): korumanın yeri burası, arayüzdeki yönlendirme yalnızca
/// kolaylık. Admin ad ve soyadı tam görür; iç notu yalnızca admin görür, kişiye söylenmez (D4).
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Admin)]
public sealed class AdminSuspensionsController : ControllerBase
{
    /// <summary>
    /// 200: askıya alınırsa ne olur (açık bildirim, iptal olacak ve çıkacağı maç sayısı). 404 <c>player.not_found</c> (oyuncu profili yok);
    /// 409 <c>profile.deleted</c>, <c>suspension.already_active</c>.
    /// </summary>
    [HttpGet("api/admin/users/{userId:guid}/suspension-preview")]
    [ProducesResponseType<SuspensionPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SuspensionPreviewResponse>> Preview(
        Guid userId, [FromServices] GetSuspensionPreviewHandler handler, CancellationToken cancellationToken) =>
        Ok(SuspensionPreviewResponse.From(await handler.HandleAsync(new GetSuspensionPreviewQuery(userId), cancellationToken)));

    /// <summary>
    /// 200: askıya alındı. Yaklaşan maçlara hesap silmedeki kural (açtığı iptal, kadrosunda olduğundan çıkar), hakkındaki açık
    /// bildirimler incelendi, bütün oturumları kapandı, kişiye mail. 400 <c>suspension.note_required</c>, <c>suspension.note_too_long</c>;
    /// 404 <c>player.not_found</c>; 409 <c>profile.deleted</c>, <c>suspension.already_active</c>.
    /// </summary>
    [HttpPost("api/admin/users/{userId:guid}/suspension")]
    [ProducesResponseType<SuspendUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SuspendUserResponse>> Suspend(
        Guid userId, SuspendUserRequest request, [FromServices] SuspendUserHandler handler, CancellationToken cancellationToken) =>
        Ok(SuspendUserResponse.From(await handler.HandleAsync(new SuspendUserCommand(User.GetActorId(), userId, request.Note), cancellationToken)));

    /// <summary>
    /// 204: askı kalktı; profil, arkadaşlıklar, geçmiş ve bekleyen istekler geri gelir (iptal edilen maçlar gelmez), kişiye mail. 404
    /// <c>player.not_found</c>; 409 <c>suspension.not_active</c>.
    /// </summary>
    [HttpDelete("api/admin/users/{userId:guid}/suspension")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Lift(Guid userId, [FromServices] LiftSuspensionHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new LiftSuspensionCommand(User.GetActorId(), userId), cancellationToken);
        return NoContent();
    }

    /// <summary>200: askıdakiler, en yeni üstte, en fazla 200.</summary>
    [HttpGet("api/admin/suspensions")]
    [ProducesResponseType<IReadOnlyList<ActiveSuspensionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<ActiveSuspensionResponse>>> List(
        [FromServices] ListSuspensionsHandler handler, CancellationToken cancellationToken)
    {
        var listed = await handler.HandleAsync(new ListSuspensionsQuery(), cancellationToken);
        return Ok(listed.Select(ActiveSuspensionResponse.From).ToList());
    }
}
