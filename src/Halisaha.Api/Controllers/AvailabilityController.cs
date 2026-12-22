using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Me;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Queries.Availability;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// "Müsaitim" (Dilim 27). Hepsi giriş ister (fallback policy) ve yalnızca kendi satırını okur/yazar: adreste kimlik yok. Auth
/// limitinin dışında; dakikada 30.
/// </summary>
[ApiController]
[Route("api/me/availability")]
[EnableRateLimiting(AvailabilityRateLimiting.PolicyName)]
public sealed class AvailabilityController : ControllerBase
{
    /// <summary>200 + müsaitliğin; yoksa ya da süresi dolduysa 204.</summary>
    [HttpGet]
    [ProducesResponseType<AvailabilityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<AvailabilityResponse>> Get(
        [FromServices] GetMyAvailabilityHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(User.GetActorId(), cancellationToken);
        return result is null ? NoContent() : Ok(AvailabilityResponse.From(result));
    }

    /// <summary>
    /// "Müsait ol": 204, eskisinin yerine. 400 <c>validation.failed</c>: gün yok ya da yedi günün dışında (geçmiş gün), dilim ya da
    /// pozisyon yok, 1–3 farklı ilçe değil, başka ilin ya da olmayan ilçe. 409 <c>availability.profile_required</c>: oyuncu profili
    /// yok (admin) ya da artık etkin değil (silindi, askıda).
    /// </summary>
    [HttpPut]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Set(
        SetAvailabilityRequest request, [FromServices] SetAvailabilityHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }

    /// <summary>"Uzat": haftalık müsaitliğe yeniden dört hafta. 204; 404 <c>availability.not_found</c>; 409 <c>availability.not_repeating</c>, <c>availability.profile_required</c>.</summary>
    [HttpPost("extend")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Extend([FromServices] ExtendAvailabilityHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(User.GetActorId(), cancellationToken);
        return NoContent();
    }

    /// <summary>"Müsait değilim": 204, satır yoksa da.</summary>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Clear([FromServices] ClearAvailabilityHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(User.GetActorId(), cancellationToken);
        return NoContent();
    }
}
