using Halisaha.Web.Session;

namespace Halisaha.Web.Device;

/// <summary>
/// WhatsApp'tan gelen bağlantıya dokununca uygulamanın açacağı sayfa. İşletim sistemi bağlantıyı uygulama açılmadan da, açıkken de
/// verebilir; sayfalar hazır olunca <see cref="Take"/> ile alınır.
/// </summary>
public sealed class AppLinks(SiteAddress site)
{
    private string? waiting;

    public event Action? Arrived;

    /// <summary>Başka sitenin ya da sayfası olmayan bir adresin bağlantısı yok sayılır.</summary>
    public void Open(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var link) || link.Scheme != site.Base.Scheme || link.Authority != site.Base.Authority
            || ReturnUrl.Sanitize(link.PathAndQuery) is var page && page == ReturnUrl.Home)
        {
            return;
        }

        waiting = page;
        Arrived?.Invoke();
    }

    /// <summary>Bekleyen sayfa, bir kez.</summary>
    public string? Take()
    {
        var page = waiting;
        waiting = null;
        return page;
    }
}
