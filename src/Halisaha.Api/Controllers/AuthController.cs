using Halisaha.Api.Authentication;
using Halisaha.Api.Contracts.Auth;
using Halisaha.Application.Commands.Login;
using Halisaha.Application.Commands.Logout;
using Halisaha.Application.Commands.Me;
using Halisaha.Application.Commands.PasswordReset;
using Halisaha.Application.Commands.Refresh;
using Halisaha.Application.Commands.Register;
using Microsoft.AspNetCore.Authorization;
using Halisaha.Api.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Halisaha.Api.Controllers;

/// <summary>
/// Kimlik endpoint'leri. Controller iş mantığı taşımaz: isteği command'a çevirir, handler'ı çağırır, sonucu
/// HTTP cevabına çevirir. Hatalar burada yakalanmaz; ApiExceptionHandler tek yerden çevirir.
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    /// <summary>
    /// Yeni oyuncu kaydı + otomatik giriş (L7). IP limiti login ile ortak (429 system.rate_limited). 201 + AuthResponse (login ile aynı gövde); Location header'ı yok
    /// (kullanıcıyı getiren adres /api/me, oluşturulan kaynağın kendi adresi değil). Oturumun refresh token'ı
    /// gövdede değil çerezde (Dilim 11, <see cref="RefreshTokenCookie"/>).
    /// </summary>
    // Handler constructor'dan değil action parametresinden alınır: her istek yalnızca kendi handler'ını oluşturur.
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Register(
        RegisterRequest request, [FromServices] RegisterHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);

        // Token taşıyan cevap hiçbir önbellekte (tarayıcı, proxy) saklanmaz (RFC 6749 5.1).
        Response.Headers.CacheControl = "no-store";
        RefreshTokenCookie.Append(Response, result.RefreshToken);
        return StatusCode(StatusCodes.Status201Created, AuthResponse.From(result));
    }

    /// <summary>
    /// E-posta ve parolayla giriş (L3, L4, L7). 200 + AuthResponse. Hatalar: 400 validation.failed (boş alan),
    /// 401 auth.invalid_credentials (kayıtsız e-posta ve yanlış parola aynı), 429 auth.locked_out (hesap kilidi) ya da
    /// system.rate_limited (IP limiti, register ile ortak). Her başarılı giriş yeni bir oturum başlatır; refresh token
    /// çerezde (Dilim 11).
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Login(
        LoginRequest request, [FromServices] LoginHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request.ToCommand(), cancellationToken);

        // Token taşıyan cevap hiçbir önbellekte (tarayıcı, proxy) saklanmaz (RFC 6749 5.1).
        Response.Headers.CacheControl = "no-store";
        RefreshTokenCookie.Append(Response, result.RefreshToken);
        return Ok(AuthResponse.From(result));
    }

    /// <summary>
    /// Oturumu yeniler (Dilim 11): çerezdeki refresh token tüketilir, yeni access token gövdede, yeni refresh token
    /// çerezde döner (gövde login ile aynı). Anonim: access token'ın süresi dolmuşken çağrılır, kimliği çerez taşır.
    /// Hata: 401 auth.refresh_invalid (çerez yok, bilinmiyor, oturum bitti/iptal ya da tekrar kullanım); çerez silinir.
    /// İstemci bu 401'de yeniden yenileme denemez, giriş ister. 429 system.rate_limited (IP başına, ayrı kota).
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RefreshRateLimiting.PolicyName)]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AuthResponse>> Refresh(
        [FromServices] RefreshSessionHandler handler, CancellationToken cancellationToken)
    {
        // Reddedilen çerez tarayıcıda kalmasın: cevap 401 ile başlarsa silinir. Hata ApiExceptionHandler'da yazıldığı
        // için controller try/catch yazmaz; OnStarting başlıklar gönderilmeden hemen önce, durum kodu belliyken çalışır.
        Response.OnStarting(() =>
        {
            if (Response.StatusCode == StatusCodes.Status401Unauthorized)
            {
                RefreshTokenCookie.Delete(Response);
            }

            return Task.CompletedTask;
        });

        var result = await handler.HandleAsync(new RefreshSessionCommand(RefreshTokenCookie.Read(Request)), cancellationToken);

        Response.Headers.CacheControl = "no-store";
        RefreshTokenCookie.Append(Response, result.RefreshToken);
        return Ok(AuthResponse.From(result));
    }

    /// <summary>
    /// Parola değiştirme (Dilim 17, K5). Giriş ister (fallback policy; anonim değil). Kimlik bu adreste çünkü refresh
    /// çerezi yalnızca <c>/api/auth</c>'a gider: bu cihazın oturumu açık kalır, diğer cihazlarınkiler kapanır. 204.
    /// 400 <c>validation.failed</c> (boş alan, yeni = eski, yeni parola politikaya uymuyor: <c>newPassword</c>),
    /// <c>auth.wrong_password</c> (mevcut parola yanlış; login'in sayacını artırır). 401 token yok. 429
    /// <c>auth.locked_out</c> ya da <c>system.rate_limited</c> (IP limiti login ile ortak).
    /// </summary>
    [HttpPost("password")]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangePassword(
        ChangePasswordRequest request, [FromServices] ChangePasswordHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(User.GetActorId(), RefreshTokenCookie.Read(Request)), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Şifremi unuttum (Dilim 23a, Karar 29). Anonim. Bu adresle bir hesap varsa sıfırlama bağlantısı mail olarak gönderilir
    /// (30 dk, tek kullanımlık). Cevap her zaman 202 ve gövdesiz: hesap var mı yok mu söylemez; mail arka planda gittiği için
    /// süre de söylemez. Aynı adrese dakikada en fazla bir mail (sonrakiler yine 202, mail yok). 400 <c>validation.failed</c>
    /// (boş ya da e-posta biçiminde değil), 429 <c>system.rate_limited</c> (IP başına ayrı kota).
    /// </summary>
    [HttpPost("password/forgot")]
    [AllowAnonymous]
    [EnableRateLimiting(PasswordResetRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordRequest request, [FromServices] RequestPasswordResetHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return Accepted();
    }

    /// <summary>
    /// Maildeki bağlantıyla yeni parola (Dilim 23a, Karar 29). Anonim. 204; kullanıcının bütün oturumları kapanır (bu cihazda
    /// da açık oturum yok: istemci giriş ister), hesap kilitliyse kilit açılır, bağlantı tükenir. 400 <c>validation.failed</c>
    /// (boş alan, yeni parola politikaya uymuyor: <c>newPassword</c>; bağlantı geçerli kalır), <c>auth.invalid_reset_token</c>
    /// (süresi dolmuş, kullanılmış, bozuk ya da başka bir hesabın: hangisi olduğu söylenmez). 429 <c>system.rate_limited</c>
    /// (IP limiti login ile ortak: token tahminine karşı da).
    /// </summary>
    [HttpPost("password/reset")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request, [FromServices] ResetPasswordHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(request.ToCommand(), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Çıkış (Dilim 11): çerezdeki oturum iptal edilir, çerez silinir, her zaman 204. Anonim: access token'ı süresi
    /// dolmuş kullanıcı da çıkabilmeli. Yalnızca bu cihazın oturumu biter. Kota yenilemeyle ortak (IP başına).
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting(RefreshRateLimiting.PolicyName)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Logout([FromServices] EndSessionHandler handler, CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new EndSessionCommand(RefreshTokenCookie.Read(Request)), cancellationToken);

        RefreshTokenCookie.Delete(Response);
        return NoContent();
    }
}
