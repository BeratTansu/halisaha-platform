using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Hosting;

/// <summary>
/// Yeni sürüm (Dilim 28): Mert bağlantıyı eski konteynerden alır, yenisinde açar. İki ayrı host, aynı veritabanı; ortak olan yalnızca
/// anahtar klasörü.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class PersistentKeysTests(ApiFixture fixture) : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"halisaha-keys-{Guid.NewGuid():N}");

    [GeneratedRegex(@"/reset-password\?user=(?<user>[0-9a-f-]{36})&token=(?<token>\S+)")]
    private static partial Regex LinkPattern();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private WebApplicationFactory<Program> Host(string volume) =>
        fixture.CreateFactory(builder => builder.UseSetting("DataProtection:KeysPath", Path.Combine(_root, volume)));

    private async Task<(Guid UserId, string Token)> LinkFromTheOldHostAsync()
    {
        await using var old = Host("volume");
        using var client = old.CreateClient();
        var (email, _, _) = await SessionCookies.RegisterAsync(client, fixture.SeededDistrictId);
        await client.PostAsJsonAsync("/api/auth/password/forgot", new { email });
        var mail = Assert.Single(await old.Services.GetRequiredService<RecordingEmailTransport>().WaitForAsync(email));
        var match = LinkPattern().Match(mail.TextBody);
        return (Guid.Parse(match.Groups["user"].Value), Uri.UnescapeDataString(match.Groups["token"].Value));
    }

    private static Task<HttpResponseMessage> ResetAsync(HttpClient client, (Guid UserId, string Token) link) =>
        client.PostAsJsonAsync("/api/auth/password/reset", new { link.UserId, link.Token, newPassword = "yeniparola2" });

    [Fact]
    public async Task TheLink_StillWorks_AfterARestart()
    {
        var link = await LinkFromTheOldHostAsync();

        await using var restarted = Host("volume");
        using var client = restarted.CreateClient();

        Assert.Equal(HttpStatusCode.NoContent, (await ResetAsync(client, link)).StatusCode);
    }

    [Fact]
    public async Task WithAnotherKeyFolder_TheLinkIsDead() // anahtarın gerçekten bu klasörden geldiğinin kanıtı
    {
        var link = await LinkFromTheOldHostAsync();

        await using var fresh = Host("empty-volume");
        using var client = fresh.CreateClient();

        Assert.Equal(HttpStatusCode.BadRequest, (await ResetAsync(client, link)).StatusCode);
    }
}
