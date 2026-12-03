namespace Halisaha.Web.Session;

/// <summary>API'nin giriş, kayıt ve yenilemede döndürdüğü gövde (Karar 11, L7).</summary>
public sealed record AuthResponse(Guid UserId, string AccessToken, int ExpiresIn)
{
    // API'deki AuthResponse ile aynı kalıp: loglanırsa token görünmesin.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"UserId = {UserId}, AccessToken = ***, ExpiresIn = {ExpiresIn}");
        return true;
    }
}

/// <summary>
/// Access token'ın tek yeri: bellek (Dilim 12, Karar 16). localStorage'a ya da çereze yazılmaz: sayfadaki bir betik
/// onu oradan alıp sekmenin dışına taşıyamasın. Sayfa yenilenince kaybolur; uygulama açılırken refresh çereziyle
/// yenisi alınır. WebAssembly'de tek kullanıcı, tek örnek (singleton).
/// </summary>
public sealed class AccessTokenStore
{
    public string? AccessToken { get; private set; }

    public Guid? UserId { get; private set; }

    public bool IsSignedIn => AccessToken is not null;

    /// <summary>Giriş, çıkış ya da oturumun düşmesi: arayüz kendini buna göre çizer.</summary>
    public event Action? Changed;

    public void Set(AuthResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        AccessToken = response.AccessToken;
        UserId = response.UserId;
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
        Changed?.Invoke();
    }
}
