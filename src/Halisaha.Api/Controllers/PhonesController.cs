using Halisaha.Api.Contracts.Phones;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Abstractions.Phones;
using Halisaha.Application.Commands.Phones;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Telefon bildirimi. Üç uç da access token istemez, kanıt gövdededir: kayıtta oturumun refresh token'ı (tüketilmez), gerisinde telefonun
/// anahtarı. Böylece uygulama kapalıyken sinyal alan telefon, oturumu yenilemeye kalkmadan okuyabilir; aynı anda iki yenileme oturumu
/// kapatırdı. Anahtar yalnızca bu telefonun bildirimlerini okutur, başka hiçbir şeye yetmez.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/mobile/phone")]
[EnableRateLimiting(PhoneAlertRateLimiting.PolicyName)]
public sealed class PhonesController : ControllerBase
{
    /// <summary>204: bu telefona sinyal gelecek. 400 <c>phone.invalid</c>; 401 <c>auth.refresh_invalid</c>; 503 <c>phone.alerts_unavailable</c>.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Register(RegisterPhoneRequest request, [FromServices] RegisterPhoneHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return NoContent();
    }

    /// <summary>204: bu telefona artık sinyal gitmez. Anahtar bilinmiyorsa da 204.</summary>
    [HttpPost("forget")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Forget(PhoneKeyRequest request, [FromServices] IPhoneDevices phones, CancellationToken cancellationToken)
    {
        await phones.ForgetAsync(request.Key ?? "", cancellationToken);
        return NoContent();
    }

    /// <summary>200: <c>since</c>'ten yeni, okunmamış bildirimler ve mesajlar; hiçbir şeyi okundu saymaz. 401 <c>phone.unknown</c>: oturum bitmiş.</summary>
    [HttpPost("alerts")]
    [ProducesResponseType<PhoneAlertsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PhoneAlertsResponse>> Alerts(
        ReadPhoneAlertsRequest request, [FromServices] ReadPhoneAlertsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ReadPhoneAlertsQuery(request.Key ?? "", request.Since), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return Ok(PhoneAlertsResponse.From(result));
    }
}
