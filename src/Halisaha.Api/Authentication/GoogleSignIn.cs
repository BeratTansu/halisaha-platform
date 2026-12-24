using System.Security.Claims;
using System.Text.Json;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Commands.Google;
using Halisaha.Application.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.DataProtection;

namespace Halisaha.Api.Authentication;

/// <summary>Google'la giriş açık mı (Dilim 37): istemci düğmeyi buna göre çizer.</summary>
public sealed record GoogleAvailability(bool Enabled);

/// <summary>
/// Google'la giriş (Dilim 37). Sayfada Google'ın betiği yok (CSP değişmedi): tarayıcı Google'a gider, dönünce sunucu kodu gizli anahtarla
/// değiştirir. Protokol (state, PKCE, tek kullanımlık çerez) ASP.NET'in Google handler'ında; burada yalnızca dönüşte ne olacağı var.
/// İki sonuç: hesap bulunduysa her zamanki oturum çerezi ve gidilecek sayfa; bulunmadıysa 15 dakikalık şifreli bir çerez ve <c>/google</c>
/// sayfası (kısa kayıt ya da parola).
/// </summary>
internal static class GoogleSignIn
{
    public const string Section = "Google";

    /// <summary>Google Cloud'daki "Authorized redirect URI" ile harfi harfine aynı.</summary>
    public const string CallbackPath = "/api/auth/google/callback";

    private const string ReturnUrlKey = "returnUrl";

    public static AuthenticationBuilder AddGoogleSignIn(this AuthenticationBuilder authentication, IConfiguration configuration)
    {
        var (clientId, secret) = (configuration[$"{Section}:ClientId"], configuration[$"{Section}:ClientSecret"]);
        var enabled = !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(secret);
        if (!enabled && !(string.IsNullOrWhiteSpace(clientId) && string.IsNullOrWhiteSpace(secret)))
        {
            throw new InvalidOperationException($"{Section}:ClientId and {Section}:ClientSecret must be set together (or both left empty).");
        }

        authentication.Services.AddSingleton(new GoogleAvailability(enabled));
        authentication.Services.AddSingleton<GoogleTicketCookie>();
        return !enabled ? authentication : authentication.AddGoogle(options =>
        {
            options.ClientId = clientId!.Trim();
            options.ClientSecret = secret!.Trim();
            options.CallbackPath = CallbackPath;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax; // Google'dan dönüş üst düzey bir GET
            options.ClaimActions.MapJsonKey("email_verified", "email_verified");
            options.ClaimActions.MapJsonKey("hd", "hd");
            options.Events.OnTicketReceived = OnTicketReceivedAsync;
            options.Events.OnRemoteFailure = OnRemoteFailure;
            // Hesap seçme ekranı hep çıksın: ortak bilgisayarda son Google hesabıyla sessizce girilmesin.
            options.Events.OnRedirectToAuthorizationEndpoint = context =>
            {
                context.Response.Redirect(context.RedirectUri + "&prompt=select_account");
                return Task.CompletedTask;
            };
        });
    }

    public static AuthenticationProperties Properties(string? returnUrl) =>
        new() { Items = { [ReturnUrlKey] = SafeReturnUrl(returnUrl) }, RedirectUri = "/" };

    /// <summary>Yalnızca kendi sayfamız: <c>//sahte.com</c>, <c>/\sahte.com</c>, tam adres ve kontrol karakteri ana sayfaya döner.</summary>
    public static string SafeReturnUrl(string? url) =>
        url is ['/', ..] && url.Length <= 512 && (url.Length == 1 || url[1] is not ('/' or '\\'))
        && !url.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
            ? url
            : "/";

    private static async Task OnTicketReceivedAsync(TicketReceivedContext context)
    {
        // Çerçevenin kendi oturumunu açmasını engeller: oturum bizim (JWT + yenileme çerezi).
        context.HandleResponse();
        var http = context.HttpContext;
        var returnUrl = SafeReturnUrl(context.Properties?.Items.TryGetValue(ReturnUrlKey, out var saved) == true ? saved : null);
        if (Read(context.Principal) is not { } google)
        {
            context.Response.Redirect(Login("failed", returnUrl));
            return;
        }

        var result = await http.RequestServices.GetRequiredService<GoogleSignInHandler>().HandleAsync(google, http.RequestAborted);
        context.Response.Headers.CacheControl = "no-store";
        switch (result.Outcome)
        {
            case GoogleSignInOutcome.SignedIn:
                RefreshTokenCookie.Append(context.Response, result.Session!.RefreshToken);
                context.Response.Redirect(returnUrl);
                break;
            case GoogleSignInOutcome.NeedsRegistration or GoogleSignInOutcome.NeedsPassword:
                http.RequestServices.GetRequiredService<GoogleTicketCookie>()
                    .Append(context.Response, new GoogleTicket(google, result.Outcome == GoogleSignInOutcome.NeedsPassword));
                context.Response.Redirect(returnUrl == "/" ? "/google" : $"/google?returnUrl={Uri.EscapeDataString(returnUrl)}");
                break;
            default:
                context.Response.Redirect(Login(result.Outcome switch
                {
                    GoogleSignInOutcome.EmailNotVerified => "unverified",
                    GoogleSignInOutcome.Suspended => "suspended",
                    GoogleSignInOutcome.NotForAdmins => "admin",
                    _ => "failed",
                }, returnUrl));
                break;
        }
    }

    // Vazgeçti, süresi doldu, başka tarayıcıdan geldi, gizli anahtar yanlış: kullanıcıya hepsi aynı cümle. Nedeni log'a yazılır, çünkü
    // çerçeve onu Information'da yazar ve canlıda görünmez. Metnin bir kısmı adresten gelebilir: kısaltılır, satır sonu temizlenir.
    private static Task OnRemoteFailure(RemoteFailureContext context)
    {
        context.HandleResponse();
        var reason = new string([.. (context.Failure?.Message ?? "unknown").Take(300).Select(c => char.IsControl(c) ? ' ' : c)]);
        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Halisaha.Api.Authentication.GoogleSignIn")
            .LogWarning("Google sign-in did not complete: {Reason}", reason);
        context.Response.Redirect(Login("failed", "/"));
        return Task.CompletedTask;
    }

    private static string Login(string reason, string returnUrl) =>
        $"/login?google={reason}" + (returnUrl == "/" ? "" : $"&returnUrl={Uri.EscapeDataString(returnUrl)}");

    private static GoogleIdentity? Read(ClaimsPrincipal? principal)
    {
        var (subject, email) = (principal?.FindFirstValue(ClaimTypes.NameIdentifier), principal?.FindFirstValue(ClaimTypes.Email));
        if (string.IsNullOrEmpty(subject) || string.IsNullOrEmpty(email))
        {
            return null;
        }

        var verified = string.Equals(principal!.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
        var authoritative = verified
            && (email.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(principal!.FindFirstValue("hd")));
        return new GoogleIdentity(
            subject, email, verified, authoritative, principal!.FindFirstValue(ClaimTypes.GivenName), principal!.FindFirstValue(ClaimTypes.Surname));
    }
}

/// <summary>Google'dan dönmüş ama hesabı henüz açılmamış ya da bağlanmamış kişi.</summary>
public sealed record GoogleTicket(GoogleIdentity Google, bool NeedsPassword);

/// <summary>
/// Kişinin Google'dan geldiğinin kanıtı, sayfa formu doldururken: şifreli ve imzalı (Data Protection), 15 dakika, HttpOnly, yalnızca
/// <c>/api/auth/google</c>'a gider. İstemci e-postayı ya da Google kimliğini göndermez; gönderse de okunmaz.
/// </summary>
internal sealed class GoogleTicketCookie(IDataProtectionProvider protection)
{
    public const string Name = "__Secure-halisaha_google";
    private const string Path = "/api/auth/google";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector("Halisaha.GoogleTicket.v1").ToTimeLimitedDataProtector();

    public void Append(HttpResponse response, GoogleTicket ticket) =>
        response.Cookies.Append(Name, _protector.Protect(JsonSerializer.Serialize(ticket), Lifetime), Options(Lifetime));

    public GoogleTicket Read(HttpRequest request)
    {
        if (request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrEmpty(value))
        {
            try
            {
                return JsonSerializer.Deserialize<GoogleTicket>(_protector.Unprotect(value)) ?? throw AuthErrors.GoogleExpired();
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Süresi dolmuş, bozuk ya da başka bir anahtarla: yeniden başlasın.
            }
        }

        throw AuthErrors.GoogleExpired();
    }

    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, Options(maxAge: null));

    private static CookieOptions Options(TimeSpan? maxAge) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = Path, MaxAge = maxAge, IsEssential = true,
    };
}
