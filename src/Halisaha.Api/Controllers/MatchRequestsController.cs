using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Requests;
using Halisaha.Application.Commands.Requests;
using Halisaha.Application.Queries.Requests;
using Microsoft.AspNetCore.Mvc;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Bir maçın başvuruları (Dilim 8). Hepsi giriş ister (fallback policy). Kim ne yapabilir handler'da ve domain'de
/// (RequestPolicy): rol değil, kaynağın sahibi (organizatör, başvuran). Gövde yok: her şey route ve token'dan.
/// </summary>
[ApiController]
[Route("api/matches/{matchId:guid}")]
public sealed class MatchRequestsController : ControllerBase
{
    /// <summary>
    /// Maça başvurur; dolu maça da (yer açılınca organizatör kabul eder). 201 <c>{ id }</c>. 403 profil yok; 404 maç
    /// yok; 409 zaten kadroda, bekleyen istek var, daha önce reddedildi, maç açık değil ya da başlamış.
    /// </summary>
    [HttpPost("applications")]
    [ProducesResponseType<ApplicationCreatedResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApplicationCreatedResponse>> Apply(
        Guid matchId, [FromServices] ApplyToMatchHandler handler, CancellationToken cancellationToken)
    {
        var requestId = await handler.HandleAsync(new ApplyToMatchCommand(User.GetActorId(), matchId), cancellationToken);

        // Tek bir isteği okuyan endpoint yok (YAGNI): Location yok, Id gövdede.
        return StatusCode(StatusCodes.Status201Created, new ApplicationCreatedResponse(requestId));
    }

    /// <summary>Bekleyen başvurular, ilk gelen üstte. Yalnızca organizatör (403 <c>match.not_organizer</c>); 404 maç yok.</summary>
    [HttpGet("requests")]
    [ProducesResponseType<IReadOnlyList<PendingApplicationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<PendingApplicationResponse>>> ListPending(
        Guid matchId, [FromServices] ListPendingApplicationsHandler handler, CancellationToken cancellationToken)
    {
        var applications = await handler.HandleAsync(new ListPendingApplicationsQuery(User.GetActorId(), matchId), cancellationToken);
        return Ok(applications.Select(PendingApplicationResponse.From).ToList());
    }

    /// <summary>
    /// Alan taraf (organizatör) kabul eder: oyuncu kadroya girer. 204. 403 <c>request.not_responder</c>; 404 maç ya da bu
    /// maçta böyle bir istek yok; 409 maç dolu (istek bekler, yer açılınca tekrar denenebilir), istek kapanmış, maç açık
    /// değil ya da başlamış. Aynı anda iki kabul son yer için yarışırsa biri geçer, diğeri 409 <c>match.full</c> alır.
    /// </summary>
    [HttpPost("requests/{requestId:guid}/accept")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Accept(
        Guid matchId, Guid requestId, [FromServices] AcceptRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RespondToRequestCommand(User.GetActorId(), matchId, requestId), cancellationToken);
        return NoContent();
    }

    /// <summary>Alan taraf (organizatör) reddeder. 204. Hatalar kabul ile aynı; dolu maç reddi engellemez.</summary>
    [HttpPost("requests/{requestId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(
        Guid matchId, Guid requestId, [FromServices] RejectRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new RespondToRequestCommand(User.GetActorId(), matchId, requestId), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Gönderen isteğini geri çeker. 204. 403 <c>request.not_creator</c> gönderen değil; 404 maç ya da bu maçta böyle
    /// bir istek yok; 409 istek kapanmış, maç açık değil ya da başlamış.
    /// </summary>
    [HttpPost("requests/{requestId:guid}/withdraw")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Withdraw(
        Guid matchId, Guid requestId, [FromServices] WithdrawRequestHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new WithdrawRequestCommand(User.GetActorId(), matchId, requestId), cancellationToken);
        return NoContent();
    }
}
