using System.Net;

namespace Halisaha.Web.Session;

/// <summary>
/// Sunucuya ulaşılamamasının tek biçimi <see cref="HttpRequestException"/>: ekranlar yalnızca onu "bağlantı yok" diye gösterir. Android
/// kopan bağlantıda ve zaman aşımında <see cref="WebException"/> fırlatır; yakalanmayan her hata uygulamanın altına "Beklenmeyen bir hata"
/// şeridini çıkarır. Cevapsız kalan istek de aynı sayılır; sayfadan ayrılınca iptal edilen istek sayılmaz.
/// </summary>
public sealed class ConnectionHandler(HttpMessageHandler inner, TimeSpan timeout) : DelegatingHandler(inner)
{
    /// <summary>İlan çözümleme gibi yavaş istekler de sığar.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limited.CancelAfter(timeout);
        try
        {
            return await base.SendAsync(request, limited.Token);
        }
        catch (WebException exception)
        {
            throw new HttpRequestException("The server could not be reached.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("The server did not answer in time.", exception);
        }
    }
}
