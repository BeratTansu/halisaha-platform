using System.Net;
using Halisaha.Web.Session;

namespace Halisaha.Web.Tests.Session;

/// <summary>Android'in kopan bağlantıda fırlattığı hata da "bağlantı yok" sayılır; yoksa uygulama hata şeridi gösterir.</summary>
public sealed class ConnectionHandlerTests
{
    [Fact]
    public async Task ABrokenConnectionOnAndroid_IsAConnectionProblem()
    {
        using var http = Client(_ => throw new WebException("Software caused connection abort"));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("api/me"));

        Assert.IsType<WebException>(exception.InnerException);
    }

    [Fact]
    public async Task ARequestWithoutAnAnswer_IsAConnectionProblem()
    {
        using var http = Client(Never, TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("api/me"));
    }

    [Fact]
    public async Task ARequestThePageGaveUp_StaysCancelled()
    {
        using var http = Client(Never);
        using var left = new CancellationTokenSource(20);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => http.GetAsync("api/me", left.Token));
    }

    private static async Task<HttpResponseMessage> Never(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new HttpResponseMessage();
    }

    private static HttpClient Client(Func<CancellationToken, Task<HttpResponseMessage>> answer, TimeSpan? timeout = null) =>
        new(new ConnectionHandler(new Stub(answer), timeout ?? ConnectionHandler.DefaultTimeout)) { BaseAddress = new Uri("https://site.test/") };

    private sealed class Stub(Func<CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(cancellationToken);
    }
}
