using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Auth;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Commands.Logout;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Commands.Refresh;
using Halisaha.Application.Commands.Register;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Telefon uygulamasının oturumu: <see cref="AuthController"/> ile aynı komutlar, aynı kotalar; refresh token çerezde değil gövdede.
/// <b>Buradaki hiçbir uç çerezi okumaz ve yazmaz.</b> Okusaydı sitedeki bir XSS, betiğin göremediği çerezi buraya gönderip token'ı
/// gövdeden alabilirdi. Kendi adresinde olması da bu yüzden: çerezin yolu <c>/api/auth</c>, tarayıcı onu buraya hiç yollamaz.
/// </summary>
[ApiController]
[Route("api/mobile/auth")]
public sealed class MobileAuthController : ControllerBase
{
    /// <summary>201: kayıt ve otomatik giriş; gövdede refresh token da var. Hatalar <c>POST /api/auth/register</c> ile aynı.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType<MobileAuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MobileAuthResponse>> Register(
        RegisterRequest request, [FromServices] RegisterHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return StatusCode(StatusCodes.Status201Created, MobileAuthResponse.From(result));
    }

    /// <summary>200: giriş. Hatalar <c>POST /api/auth/login</c> ile aynı.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType<MobileAuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MobileAuthResponse>> Login(
        LoginRequest request, [FromServices] LoginHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return Ok(MobileAuthResponse.From(result));
    }

    /// <summary>200: gövdedeki refresh token tüketilir, yenisi gövdede döner. 401 <c>auth.refresh_invalid</c>: uygulama giriş ister.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RefreshRateLimiting.PolicyName)]
    [ProducesResponseType<MobileAuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<MobileAuthResponse>> Refresh(
        MobileSessionRequest request, [FromServices] RefreshSessionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RefreshSessionCommand(request.RefreshToken), cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return Ok(MobileAuthResponse.From(result));
    }

    /// <summary>204: bu telefonun oturumu bitti; token yoksa ya da bilinmiyorsa da 204.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting(RefreshRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Logout(
        MobileSessionRequest request, [FromServices] EndSessionHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new EndSessionCommand(request.RefreshToken), cancellationToken);
        return NoContent();
    }

    /// <summary>204: parola değişti; gövdedeki token'ın oturumu açık kalır, ötekiler kapanır. Hatalar <c>POST /api/auth/password</c> ile aynı.</summary>
    [HttpPost("password")]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangePassword(
        MobileChangePasswordRequest request, [FromServices] ChangePasswordHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId()), cancellationToken);
        return NoContent();
    }
}
