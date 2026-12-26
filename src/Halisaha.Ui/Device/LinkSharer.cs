using Microsoft.JSInterop;

namespace Halisaha.Web.Device;

public enum ShareOutcome { Shared, Copied, Failed }

/// <summary>Bağlantı paylaşma: tarayıcıda sayfanın, telefonda uygulamanın paylaşım menüsü.</summary>
public interface ILinkSharer
{
    /// <summary>Hiç fırlatmaz. Vazgeçmek de <see cref="ShareOutcome.Shared"/>: söylenecek bir şey yok.</summary>
    Task<ShareOutcome> ShareAsync(string url, string title);
}

/// <summary>wwwroot/js/share.js: sistemin menüsü yoksa panoya kopyalar.</summary>
public sealed class BrowserLinkSharer(IJSRuntime js) : ILinkSharer
{
    public async Task<ShareOutcome> ShareAsync(string url, string title)
    {
        try
        {
            return await js.InvokeAsync<string>("halisahaShare.share", url, title) switch
            {
                "copied" => ShareOutcome.Copied,
                "failed" => ShareOutcome.Failed,
                _ => ShareOutcome.Shared,
            };
        }
        catch (JSException)
        {
            return ShareOutcome.Failed;
        }
    }
}
