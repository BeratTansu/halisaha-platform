namespace Halisaha.Web.Session;

/// <summary>API'nin giriş, kayıt ve yenilemede döndürdüğü gövde (Karar 11, L7).</summary>
/// <param name="RefreshToken">Yalnızca telefonda dolu; sitede token çerezdedir.</param>
public sealed record AuthResponse(Guid UserId, string AccessToken, int ExpiresIn, string? RefreshToken = null)
{
    // API'deki AuthResponse ile aynı kalıp: loglanırsa token görünmesin.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, AccessToken = ***, ExpiresIn = {ExpiresIn}, RefreshToken = ***");
        return true;
    }
}

/// <summary>
/// Access token'ın tek yeri: bellek (Dilim 12, Karar 16). localStorage'a ya da çereze yazılmaz: sayfadaki bir betik
/// onu oradan alıp sekmenin dışına taşıyamasın. Sayfa yenilenince kaybolur; uygulama açılırken refresh çereziyle
/// yenisi alınır. WebAssembly'de tek kullanıcı, tek örnek (singleton).
/// </summary>
public sealed class AccessTokenStore(TimeProvider? clock = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private DateTimeOffset expiresAt;

    public string? AccessToken { get; private set; }

    public Guid? UserId { get; private set; }

    public bool IsSignedIn => AccessToken is not null;

    /// <summary>
    /// Dilim 26 Parti 2: token'daki "role" Admin mi. Yalnızca yönlendirme ve hangi çerçevenin çizileceği için (girişten sonra
    /// <c>/admin</c>, oyuncu sekmeleri gizli); koruma API'de, rol orada her istekte imzalı token'dan okunur. İmza burada
    /// doğrulanmaz: elle değiştirilmiş bir token yalnızca yanlış ekranı açar, API 401 ya da 403 verir.
    /// </summary>
    public bool IsAdmin { get; private set; }

    /// <summary>
    /// Dilim 33: canlı bağlantı token'ı baştan ister, 401 görüp yenileyemez (tarayıcı WebSocket'in durum kodunu söylemez). Oturum yoksa doğru.
    /// </summary>
    public bool ExpiresWithin(TimeSpan margin) => AccessToken is null || clock.GetUtcNow() + margin >= expiresAt;

    /// <summary>Giriş, çıkış ya da oturumun düşmesi: arayüz kendini buna göre çizer.</summary>
    public event Action? Changed;

    public void Set(AuthResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        AccessToken = response.AccessToken;
        UserId = response.UserId;
        expiresAt = clock.GetUtcNow().AddSeconds(response.ExpiresIn);
        IsAdmin = TokenRoles.Contains(response.AccessToken, "Admin");
        Changed?.Invoke();
    }

    public void Clear()
    {
        if (AccessToken is null && UserId is null)
        {
            return;
        }

        AccessToken = null;
        UserId = null;
        IsAdmin = false;
        Changed?.Invoke();
    }
}
