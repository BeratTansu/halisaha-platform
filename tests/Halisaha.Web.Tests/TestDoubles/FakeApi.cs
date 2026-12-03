using System.Net;
using System.Text;

namespace Halisaha.Web.Tests.TestDoubles;

/// <summary>
/// Sahte API: "POST api/auth/login" gibi bir anahtara cevap verir, gelen istekleri gövdeleriyle kaydeder.
/// Tanımsız bir adres testin bilmediği bir isteği yakalasın diye 500 döner.
/// </summary>
public sealed class FakeApi : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = [];

    public List<(string Route, string? Body)> Requests { get; } = [];

    public bool Offline { get; set; }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Problem(HttpStatusCode status, string code, string errors = "{}") =>
        new(status)
        {
            Content = new StringContent(
                $$"""{"status":{{(int)status}},"code":"{{code}}","errors":{{errors}}}""", Encoding.UTF8, "application/problem+json"),
        };

    public FakeApi On(string route, Func<HttpResponseMessage> respond)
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

        if (Offline)
        {
            throw new HttpRequestException("offline");
        }

        return _routes.TryGetValue(route, out var respond) ? respond() : new HttpResponseMessage(HttpStatusCode.InternalServerError);
    }
}
