using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>Firebase'in yerine geçen taraf: jeton verir, gönderilen gövdeleri saklar. Kuyruk, imza ve istek gerçek.</summary>
public sealed class FirebaseStub : HttpMessageHandler
{
    public const string ProjectId = "stub-project";

    private readonly RSA _rsa = RSA.Create(2048);

    /// <summary>Gönderilen gövdeler, olduğu gibi.</summary>
    public ConcurrentQueue<string> Sent { get; } = new();

    public ConcurrentQueue<string> TokenForms { get; } = new();

    public Func<string, HttpResponseMessage> Answer { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

    public RSA Key => _rsa;

    public string ServiceAccount => Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(new
    {
        type = "service_account", project_id = ProjectId, client_email = "push@stub", private_key = _rsa.ExportPkcs8PrivateKeyPem(),
    }));

    public void Configure(IWebHostBuilder builder)
    {
        builder.UseSetting("Push:ServiceAccount", ServiceAccount);
        builder.ConfigureTestServices(services => services.AddHttpClient("Firebase").ConfigurePrimaryHttpMessageHandler(() => new Unowned(this)));
    }

    /// <summary>Bu adreslere giden ilk <paramref name="count"/> sinyali bekler; sırası önemsiz.</summary>
    public async Task<string[]> WaitAsync(int count)
    {
        for (var i = 0; i < 100 && Sent.Count < count; i++)
        {
            await Task.Delay(100);
        }

        return [.. Sent.Select(b => JsonDocument.Parse(b).RootElement.GetProperty("message").GetProperty("token").GetString()!).Order()];
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        if (request.RequestUri!.Host == "oauth2.googleapis.com")
        {
            TokenForms.Enqueue(body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"stub-access","expires_in":3600,"token_type":"Bearer"}""", Encoding.UTF8, "application/json"),
            };
        }

        Assert.Equal($"https://fcm.googleapis.com/v1/projects/{ProjectId}/messages:send", request.RequestUri.AbsoluteUri);
        Assert.Equal("Bearer stub-access", request.Headers.Authorization!.ToString());
        Sent.Enqueue(body);
        return Answer(JsonDocument.Parse(body).RootElement.GetProperty("message").GetProperty("token").GetString()!);
    }

    // Factory handler'ı süresi dolunca atar; sahtesi testin sonuna dek yaşasın.
    private sealed class Unowned(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override void Dispose(bool disposing)
        {
        }
    }
}
