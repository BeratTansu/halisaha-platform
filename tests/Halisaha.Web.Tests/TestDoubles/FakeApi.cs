using System.Net;
using System.Text;

namespace Halisaha.Web.Tests.TestDoubles;

/// <summary>
/// Sahte API: "POST api/auth/login" gibi bir anahtara cevap verir, gelen istekleri gövdeleriyle kaydeder.
/// Tanımsız bir adres testin bilmediği bir isteği yakalasın diye 500 döner.
/// </summary>
public sealed class FakeApi : HttpMessageHandler
{
    private readonly Dictionary<string, Func<Task<HttpResponseMessage>>> _routes = [];

    public List<(string Route, string? Body)> Requests { get; } = [];

    /// <summary>Gelen isteklerin sorgusuyla birlikte adresi ("/api/me/matches?when=past&amp;page=1").</summary>
    public List<string> Urls { get; } = [];

    public bool Offline { get; set; }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Problem(HttpStatusCode status, string code, string errors = "{}", string? supportEmail = null) =>
        new(status)
        {
            Content = new StringContent(
                supportEmail is null
                    ? $$"""{"status":{{(int)status}},"code":"{{code}}","errors":{{errors}}}"""
                    : $$"""{"status":{{(int)status}},"code":"{{code}}","errors":{{errors}},"supportEmail":"{{supportEmail}}"}""",
                Encoding.UTF8, "application/problem+json"),
        };

    public FakeApi On(string route, Func<HttpResponseMessage> respond)
    {
        _routes[route] = () => Task.FromResult(respond());
        return this;
    }

    /// <summary>Cevabı testin bitirdiği istek (Dilim 13): "yükleniyor" anını görmek için.</summary>
    public FakeApi OnAsync(string route, Func<Task<HttpResponseMessage>> respond)
    {
        _routes[route] = respond;
        return this;
    }

    public FakeApi On(string route, HttpStatusCode status, string json) => On(route, () => Json(status, json));

    public HttpClient Client() => new(this) { BaseAddress = new Uri("https://halisaha.test/") };

    public IEnumerable<string> Routes => Requests.Select(r => r.Route);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var route = $"{request.Method} {request.RequestUri!.AbsolutePath.TrimStart('/')}";
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add((route, body));
        Urls.Add(request.RequestUri.PathAndQuery);

        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        return _routes.TryGetValue(route, out var respond) ? await respond() : new HttpResponseMessage(HttpStatusCode.InternalServerError);
    }
}
