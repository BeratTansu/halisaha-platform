using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Api.Authentication;

/// <summary>
/// Refresh token'ın tarayıcıdaki yeri (Dilim 11, karar 1A: Blazor WebAssembly). Cevap gövdesine konmaz: gövdedeki
/// değer sayfadaki koda açıktır ve bir XSS onu çalıp 30 gün kullanabilirdi. Çerez:
/// <list type="bullet">
/// <item>HttpOnly: sayfadaki kod (JavaScript, WASM) okuyamaz.</item>
/// <item>Secure: yalnızca HTTPS'te gider. Adın <c>__Secure-</c> öneki tarayıcıya bunu zorunlu kılar.</item>
/// <item>SameSite=Strict: başka bir siteden tetiklenen istekte gitmez (CSRF). Uygulama ve API aynı site olmalı
/// (ör. app.ornek.com ve api.ornek.com); farklı sitelerde çerez hiç gitmez, deploy'da bilinçli seçilir.</item>
/// <item>Path=/api/auth: yalnızca kimlik endpoint'lerine gider, maç istekleriyle her yere taşınmaz.</item>
/// <item>Expires = oturumun bitişi (karar 2A: her oturum aynı süre, "Beni hatırla" yok).</item>
/// </list>
/// Mobil istemci (MAUI) gelince gövdeyle taşıma bunun yanına eklenir; bu sözleşme değişmez.
/// </summary>
public static class RefreshTokenCookie
{
    public const string Name = "__Secure-halisaha_refresh";

    public const string Path = "/api/auth";

    public static void Append(HttpResponse response, IssuedRefreshToken token)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(token);

        response.Cookies.Append(Name, token.Value, Options(token.ExpiresAt));
    }

    /// <summary>
    /// Tarayıcıdaki çerezi siler (geçmiş bir Expires ile aynı ad ve yol). Ad, yol ve öznitelikler yazarkenkiyle aynı
    /// olmalı; yol farklı olsaydı tarayıcı onu başka bir çerez sayar ve asıl çerez kalırdı.
    /// </summary>
    public static void Delete(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        response.Cookies.Delete(Name, Options(expires: null));
    }

    /// <summary>İstekteki değer; yoksa ya da boşsa null.</summary>
    public static string? Read(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Cookies.TryGetValue(Name, out var value) && !string.IsNullOrEmpty(value) ? value : null;
    }

    private static CookieOptions Options(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        // Oturum çerezi işlevsel zorunluluktur, izin (consent) politikasına takılmaz.
        IsEssential = true,
    };
}
