using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Halisaha.Infrastructure.Push;

internal enum PushOutcome
{
    Sent,

    /// <summary>Uygulama silinmiş ya da adres yenilenmiş: kayıt da silinir.</summary>
    Gone,

    /// <summary>Firebase ulaşılamıyor, meşgul ya da ayar yanlış.</summary>
    Failed,
}

/// <summary>Telefona sinyal gönderen; testte sahtesi var.</summary>
internal interface IPushTransport
{
    Task<PushOutcome> SignalAsync(string address, CancellationToken cancellationToken);
}

/// <summary>
/// Firebase Cloud Messaging (HTTP v1). Giden gövde her telefona aynı: adres ve "yeni" sözcüğü. Ad, metin, maç ya da tür yok; içeriği telefon
/// bizim sunucudan okur. Erişim anahtarı hizmet hesabıyla imzalanan bir JWT'yle alınır ve süresi bitene dek bellekte tutulur.
/// </summary>
internal sealed class FirebaseTransport(IHttpClientFactory clients, IOptions<PushOptions> options, TimeProvider timeProvider) : IPushTransport, IDisposable
{
    public const string ClientName = "Firebase";

    internal static readonly Uri TokenAddress = new("https://oauth2.googleapis.com/token");

    private const string Scope = "https://www.googleapis.com/auth/firebase.messaging";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private (string Token, DateTimeOffset Until)? _access;

    public async Task<PushOutcome> SignalAsync(string address, CancellationToken cancellationToken)
    {
        var account = FirebaseAccount.TryParse(options.Value.ServiceAccount) ?? throw new InvalidOperationException("Push:ServiceAccount is not set.");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{account.ProjectId}/messages:send")
        {
            // high: telefon uykudayken de gelsin. collapse_key: kapalı telefona açılınca bir tane gitsin, içerik zaten okunuyor.
            Content = JsonContent.Create(new
            {
                message = new
                {
                    token = address,
                    data = new { kind = "new" },
                    android = new { priority = "HIGH", ttl = "86400s", collapse_key = "new" },
                },
            }),
        };
        var http = clients.CreateClient(ClientName);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AccessTokenAsync(http, account, cancellationToken));
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return PushOutcome.Sent;
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _access = null;
        }

        // 404 tek başına yetmez: proje adı yanlışsa da 404 gelir ve bütün telefonlar silinirdi.
        return response.StatusCode == HttpStatusCode.NotFound
            && (await response.Content.ReadAsStringAsync(cancellationToken)).Contains("\"UNREGISTERED\"", StringComparison.Ordinal)
            ? PushOutcome.Gone
            : PushOutcome.Failed;
    }

    public void Dispose() => _gate.Dispose();

    private async Task<string> AccessTokenAsync(HttpClient http, FirebaseAccount account, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (_access is { } known && known.Until > now)
            {
                return known.Token;
            }

            using var rsa = RSA.Create();
            rsa.ImportFromPem(account.PrivateKey);
            // Önbellek kapalı: anahtar bu blokta atılıyor, kitaplık imzalayıcıyı saklarsa ikinci kullanım atılmış anahtara düşer.
            var key = new RsaSecurityKey(rsa) { CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false } };
            var assertion = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
            {
                Issuer = account.ClientEmail,
                Audience = TokenAddress.AbsoluteUri,
                IssuedAt = now.UtcDateTime,
                Expires = now.AddHours(1).UtcDateTime,
                Claims = new Dictionary<string, object> { ["scope"] = Scope },
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
            });
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = assertion,
            });
            using var response = await http.PostAsync(TokenAddress, form, cancellationToken);
            response.EnsureSuccessStatusCode();
            var issued = await response.Content.ReadFromJsonAsync<AccessGrant>(cancellationToken) ?? throw new JsonException("Empty token answer.");
            _access = (issued.AccessToken, now.AddSeconds(issued.ExpiresIn) - TimeSpan.FromMinutes(5));
            return issued.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record AccessGrant([property: JsonPropertyName("access_token")] string AccessToken, [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
