using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Auth;
using Halisaha.Api.RateLimiting;
using Halisaha.Application.Commands;
using Halisaha.Application.Commands.Google;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Google'la giriş (Dilim 37). Hepsi anonim: kişi henüz giriş yapmadı. Dönüş ucu (<c>/api/auth/google/callback</c>) burada değil,
/// kimlik doğrulama katmanında (<see cref="GoogleSignIn"/>).
/// </summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting(AuthRateLimiting.PolicyName)]
public sealed class GoogleAuthController : ControllerBase
{
    /// <summary>200 <c>{ google, phoneAlerts }</c>: sunucuda Google ve Firebase ayarı var mı.</summary>
    [HttpGet("api/auth/options")]
    [DisableRateLimiting]
    [ProducesResponseType<SignInOptionsResponse>(StatusCodes.Status200OK)]
    public ActionResult<SignInOptionsResponse> SignInOptions(
        [FromServices] GoogleAvailability google, [FromServices] Halisaha.Application.Abstractions.Phones.IPhoneSignals phones) =>
        Ok(new SignInOptionsResponse(google.Enabled, phones.Enabled));

    /// <summary>302 Google'a. Tarayıcı bu adrese gider (fetch değil). <c>returnUrl</c> yalnızca kendi sayfamız olabilir. 404 Google kapalı.</summary>
    [HttpGet("api/auth/google/start")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult Start([FromQuery] string? returnUrl, [FromServices] GoogleAvailability google) =>
        google.Enabled ? Challenge(GoogleSignIn.Properties(returnUrl), GoogleDefaults.AuthenticationScheme) : NotFound();

    /// <summary>200: Google'dan dönen kişi (15 dk). 404 <c>auth.google_expired</c>.</summary>
    [HttpGet("api/auth/google/ticket")]
    [ProducesResponseType<GoogleTicketResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public ActionResult<GoogleTicketResponse> Ticket([FromServices] IServiceProvider services)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(GoogleTicketResponse.From(services.GetRequiredService<GoogleTicketCookie>().Read(Request)));
    }

    /// <summary>
    /// 201 + oturum (login ile aynı gövde): kısa kayıt. 400 <c>validation.failed</c>, <c>profile.district_not_found</c>; 404
    /// <c>auth.google_expired</c>; 409 <c>auth.email_taken</c>.
    /// </summary>
    [HttpPost("api/auth/google/register")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(
        GoogleRegisterRequest request, [FromServices] RegisterWithGoogleHandler handler, [FromServices] IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var ticket = services.GetRequiredService<GoogleTicketCookie>().Read(Request);
        var result = await handler.HandleAsync(
            new RegisterWithGoogleCommand(ticket.Google, request.FirstName, request.LastName, request.PreferredDistrictId, request.IsAdult), cancellationToken);
        return SignedIn(StatusCodes.Status201Created, result);
    }

    /// <summary>
    /// 200 + oturum: aynı e-postalı hesabın parolası doğruysa Google bağlanır. 401 <c>auth.invalid_credentials</c>; 403
    /// <c>account.suspended</c>, <c>auth.google_admin</c>; 404 <c>auth.google_expired</c>; 429 <c>auth.locked_out</c> (girişle ortak sayaç).
    /// </summary>
    [HttpPost("api/auth/google/link")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Link(
        GoogleLinkRequest request, [FromServices] LinkGoogleHandler handler, [FromServices] IServiceProvider services, CancellationToken cancellationToken)
    {
        var ticket = services.GetRequiredService<GoogleTicketCookie>().Read(Request);
        return SignedIn(StatusCodes.Status200OK, await handler.HandleAsync(new LinkGoogleCommand(ticket.Google, request.Password), cancellationToken));
    }

    private ObjectResult SignedIn(int status, AuthResult result)
    {
        Response.Headers.CacheControl = "no-store";
        GoogleTicketCookie.Delete(Response);
        RefreshTokenCookie.Append(Response, result.RefreshToken);
        return StatusCode(status, AuthResponse.From(result));
    }
}
