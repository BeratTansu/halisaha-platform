using Microsoft.JSInterop;

namespace Halisaha.Web.Session;

/// <summary>Yenileme isteğinin sonucu.</summary>
public enum RefreshOutcome
{
    /// <summary>Yeni access token alındı.</summary>
    Refreshed,

    /// <summary>API reddetti (401 auth.refresh_invalid): oturum bitti, giriş gerekir.</summary>
    Rejected,

    /// <summary>API'ye ulaşılamadı (ağ yok, sunucu kapalı). Oturum bitmiş sayılmaz.</summary>
    Unavailable,
}

/// <summary>Yenilemeyi kim yapar: tarayıcıda sekmeler arası kilitle (Web Locks); testlerde sahtesi.</summary>
public interface IRefreshCoordinator
{
    Task<(RefreshOutcome Outcome, AuthResponse? Response)> RefreshAsync();
}

/// <summary>
/// Tarayıcıdaki yenileme (Dilim 12, Karar 16 karar 3B). İstek <c>wwwroot/js/session.js</c>'de, sekmeler arası kilidin
/// İÇİNDE yapılır: aynı anda açılan sekmeler sırayla yeniler, ilkinin yeni çerezi ötekine ulaşır, sunucu kimseyi
/// "çalınmış token" sanmaz. Kilit desteklenmeyen tarayıcıda kilitsiz yenilenir (3A gibi davranır).
/// </summary>
public sealed class BrowserRefreshCoordinator(IJSRuntime js) : IRefreshCoordinator
{
    public async Task<(RefreshOutcome Outcome, AuthResponse? Response)> RefreshAsync()
    {
        try
        {
            var response = await js.InvokeAsync<AuthResponse?>("halisahaSession.refresh");
            return response is null ? (RefreshOutcome.Rejected, null) : (RefreshOutcome.Refreshed, response);
        }
        catch (JSException)
        {
            // fetch ağ hatasında fırlatır: sunucuya ulaşılamadı, oturum hakkında bir şey bilmiyoruz.
            return (RefreshOutcome.Unavailable, null);
        }
    }
}

/// <summary>
/// Bir sekmenin içinde tek yenileme (Dilim 12). Aynı anda 401 alan beş istek tek bir yenilemeyi bekler: beş ayrı
/// yenileme aynı çerezi beş kez gönderir ve sunucu dördünü tekrar kullanım sayıp oturumu düşürürdü.
/// Sonuç: yenilendiyse token yazılır; reddedildiyse token silinir ve oturum açıktıysa <see cref="SessionEnded"/>
/// (arayüz giriş ekranına, kaldığı yere dönüş adresiyle gider); ağ yoksa hiçbir şey değişmez.
/// </summary>
public sealed class SessionRefresher(IRefreshCoordinator coordinator, AccessTokenStore tokens)
{
    private readonly object _gate = new();
    private Task<RefreshOutcome>? _inFlight;

    /// <summary>Açık bir oturum reddedilen yenilemeyle bitti (30. gün, başka cihazdan iptal, tekrar kullanım).</summary>
    public event Action? SessionEnded;

    public Task<RefreshOutcome> RefreshAsync()
    {
        lock (_gate)
        {
            if (_inFlight is not null)
            {
                return _inFlight;
            }

            // Hemen biten yenileme saklanmaz: RunAsync alanı bu atamadan önce boşaltmış olur, biten görev sonsuza kadar "sürüyor"
            // sayılırdı. Telefonda depo boşsa böyle biter; sonraki her yenileme de o eski reddi alırdı.
            var run = RunAsync();
            if (!run.IsCompleted)
            {
                _inFlight = run;
            }

            return run;
        }
    }

    private async Task<RefreshOutcome> RunAsync()
    {
        try
        {
            var wasSignedIn = tokens.IsSignedIn;
            var (outcome, response) = await coordinator.RefreshAsync();

            switch (outcome)
            {
                case RefreshOutcome.Refreshed:
                    tokens.Set(response!);
                    break;
                case RefreshOutcome.Rejected:
                    tokens.Clear();
                    if (wasSignedIn)
                    {
                        SessionEnded?.Invoke();
                    }

                    break;
            }

            return outcome;
        }
        finally
        {
            lock (_gate)
            {
                _inFlight = null;
            }
        }
    }
}
