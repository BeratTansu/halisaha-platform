using System.Net;
using System.Net.Http.Headers;

namespace Halisaha.Web.Session;

/// <summary>
/// Uygulamanın her API isteği buradan geçer (Dilim 12, Karar 16 "istemciye kalan işler"):
/// <list type="number">
/// <item>Bellekteki access token Authorization başlığına yazılır.</item>
/// <item>Cevap 401 ise bir kez yenilenir ve istek yeni token'la bir kez daha gönderilir. İkinci 401'de durur:
/// sonsuz döngü yok.</item>
/// <item>Kimlik endpoint'lerinde (giriş, kayıt, yenileme, çıkış) yenilenmez: oralardaki 401 "parola yanlış" ya da
/// "oturum bitti" demektir, yenilemek bir şey çözmez (L3 notu).</item>
/// </list>
/// </summary>
public sealed class AuthorizingHandler(AccessTokenStore tokens, SessionRefresher refresher) : DelegatingHandler
{
    private static readonly string[] AuthPaths =
        ["/api/auth/login", "/api/auth/register", "/api/auth/refresh", "/api/auth/logout",
         "/api/auth/google/register", "/api/auth/google/link",
         "/api/mobile/auth/login", "/api/mobile/auth/register", "/api/mobile/auth/refresh", "/api/mobile/auth/logout"];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (IsAuthEndpoint(request.RequestUri))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        // Yeniden göndermek için gövde baştan okunabilir olmalı: aynı HttpRequestMessage iki kez gönderilemez.
        var body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);

        var response = await base.SendAsync(WithToken(request), cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        if (await refresher.RefreshAsync() != RefreshOutcome.Refreshed)
        {
            return response;
        }

        response.Dispose();
        using var retry = Clone(request, body);
        return await base.SendAsync(WithToken(retry), cancellationToken);
    }

    private HttpRequestMessage WithToken(HttpRequestMessage request)
    {
        request.Headers.Authorization = tokens.AccessToken is { } token
            ? new AuthenticationHeaderValue("Bearer", token)
            : null;
        return request;
    }

    private static bool IsAuthEndpoint(Uri? uri)
    {
        var path = uri is null ? string.Empty : uri.IsAbsoluteUri ? uri.AbsolutePath : uri.OriginalString.Split('?')[0];
        return AuthPaths.Any(p => string.Equals(path.TrimEnd('/'), p, StringComparison.OrdinalIgnoreCase));
    }

    private static HttpRequestMessage Clone(HttpRequestMessage request, byte[]? body)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var header in request.Headers.Where(h => h.Key != "Authorization"))
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (body is not null)
        {
            clone.Content = new ByteArrayContent(body);
            foreach (var header in request.Content!.Headers)
            {
                clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        foreach (var option in request.Options)
        {
            clone.Options.TryAdd(option.Key, option.Value);
        }

        return clone;
    }
}
