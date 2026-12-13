using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Friends;
using Halisaha.Application.Authorization;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Friends;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Bildir (Dilim 26, A8 + B6) ve admin listesi (B7). Bildirmek giriş ister; bildirim aynı anda engeldir ve bildirilen hiçbir yerde
/// öğrenmez. Admin uçları yalnızca Admin rolü (403 diğerlerine); notu yalnızca admin görür.
/// </summary>
[ApiController]
public sealed class ReportsController : ControllerBase
{
    /// <summary>
    /// 204: bildirildi ve engellendi. 400 <c>report.self</c>, <c>report.note_too_long</c>, şekil; 403 <c>report.not_allowed</c>
    /// (tanımadığın biri: arkadaşın, sana istek atan ya da son 30 günde aynı maçta olduğun değil) ya da <c>profile.required</c>;
    /// 404 <c>player.not_found</c>; 409 <c>report.already_open</c>; 429 <c>report.too_many</c> (günde 10).
    /// </summary>
    [HttpPost("api/reports")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Report(ReportPlayerRequest request, [FromServices] ReportPlayerHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ReportPlayerCommand(User.GetActorId(), request.UserId, request.Reason, request.Note), cancellationToken);
        return NoContent();
    }

    /// <summary>200: bildirimler, en yeni üstte, en fazla 200. <c>?status=open</c> yalnızca incelenmemişler. Yalnızca admin.</summary>
    [HttpGet("api/admin/reports")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType<IReadOnlyList<AdminReportResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<AdminReportResponse>>> List(
        [FromServices] ListReportsHandler handler, CancellationToken cancellationToken, [FromQuery] string? status = null)
    {
        var reports = await handler.HandleAsync(new ListReportsQuery(OpenOnly: status == "open"), cancellationToken);
        return Ok(reports.Select(AdminReportResponse.From).ToList());
    }

    /// <summary>204: incelendi olarak işaretlendi (tekrar çağrılabilir). 404 <c>report.not_found</c>. Yalnızca admin.</summary>
    [HttpPost("api/admin/reports/{reportId:guid}/review")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Review(Guid reportId, [FromServices] ReviewReportHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ReviewReportCommand(User.GetActorId(), reportId), cancellationToken);
        return NoContent();
    }
}
