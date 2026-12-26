using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Abstractions.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Web;

/// <summary>
/// Uygulama (Blazor WebAssembly) API ile aynı adresten sunulur (Dilim 12). Sayfa adresleri uygulamanın index.html'ine
/// düşer, giriş istemez; /api ile başlayan bilinmeyen adres düşmez, eskisi gibi JSON 401 / 404 alır. Uygulama
/// dosyaları test host'una <c>UseStaticWebAssets</c> ile yüklenir (canlıda publish'in wwwroot'undan gelir).
/// </summary>
[Collection(ApiCollection.Name)]
public sealed partial class WebHostingTests(ApiFixture fixture) : IAsyncLifetime
{
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = fixture.CreateFactory(builder => builder.UseStaticWebAssets());
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/matches/3f2a9c1e-5b7d-4e8a-9c21-7d4e5f6a8b90")]
    [InlineData("/login?returnUrl=%2Fmatches%2F1")]
    public async Task PageAddresses_ServeTheApp_WithoutSigningIn(string url)
    {
        var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<html lang=\"tr\">", html, StringComparison.Ordinal);
        Assert.Contains("<title>Topçu Lazım</title>", html, StringComparison.Ordinal);
    }

    /// <summary>WhatsApp kartı: gün, saat, eksik, saha. Kişi yok; bağlantıda belirteç varsa karta yazılmaz.</summary>
    [Fact]
    public async Task ASharedMatch_HasItsOwnCard_AndTheRestHaveTheGeneralOne()
    {
        await using var scene = new MatchScenario(fixture);
        var ahmet = await scene.RegisterAsync("Ahmetcan", "Yılmazoğlu");
        var matchId = await scene.CreateMatchAsync(ahmet.Token, teamSize: 3);
        await scene.QueryAsync(c => c.Matches.Where(m => m.Id == matchId).Select(m => m.Venue!)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Name, "A\"><script>x</script>" + matchId)));
        await scene.QueryAsync(c => c.Matches.Where(m => m.Id == matchId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.StartsAt, new DateTimeOffset(2030, 1, 1, 21, 30, 0, TimeSpan.Zero))));

        var html = await _client.GetStringAsync($"/matches/{matchId}");

        Assert.Equal("Çar 2 Oca 00:30, 5 kişi lazım", Card(html, "title")); // Türkiye saatiyle ertesi gün
        Assert.Contains("3 kişilik takımlar", Card(html, "description"), StringComparison.Ordinal);
        Assert.DoesNotContain("<script>x", html, StringComparison.Ordinal); // saha adı etiketten çıkamaz
        Assert.DoesNotContain("Ahmetcan", WebUtility.HtmlDecode(html), StringComparison.Ordinal);
        Assert.StartsWith("http", Card(html, "image"), StringComparison.Ordinal); // WhatsApp göreli adresi okumaz
        Assert.Equal("image/png", (await _client.GetAsync("/img/share.png")).Content.Headers.ContentType?.MediaType);

        foreach (var url in new[] { "/", $"/matches/{Guid.NewGuid()}", "/t/gizli-belirtec" })
        {
            var general = await _client.GetStringAsync(url);
            Assert.Equal("Topçu Lazım", Card(general, "title"));
            Assert.DoesNotContain("gizli-belirtec", general, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheScriptTheAppLoads_IsServed()
    {
        var html = await _client.GetStringAsync("/");

        // Dilim 28: yer tutucu kalmamalı. Derlemede doluyor ama yayımlanan sürümde kalıyordu: site canlıda boş açılırdı, bu test
        // ise yeşildi. Sayfa artık iki yerde de aynı dosya.
        Assert.DoesNotContain("#[", html, StringComparison.Ordinal);
        var script = ScriptSource().Match(html);
        Assert.True(script.Success, "index.html references the Blazor script");
        var response = await _client.GetAsync("/" + script.Groups["src"].Value);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task TheFonts_AreServedFromTheAppItself()
    {
        // Dilim 15: fontlar kendi sunucumuzdan (Google'a istek yok). index.html'in ön yüklediği ve fonts.css'in istediği her
        // dosya gerçekten sunuluyor olmalı; yoksa tarayıcı sessizce sistem fontuna düşer.
        var html = await _client.GetStringAsync("/");
        var css = await _client.GetStringAsync("/css/fonts.css");
        var files = System.Text.RegularExpressions.Regex.Matches(html + css, @"fonts/(?<file>[a-z0-9-]+\.woff2)")
            .Select(m => m.Groups["file"].Value).Distinct().ToList();

        Assert.Contains("css/fonts.css", html);
        Assert.Equal(2, files.Count); // latin ve latin-ext, tek değişken dosya
        foreach (var file in files)
        {
            var response = await _client.GetAsync("/fonts/" + file);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("font/woff2", response.Content.Headers.ContentType?.MediaType);
        }

        Assert.DoesNotContain("googleapis", html + css);
    }

    [Theory]
    [InlineData("/api/nope")]
    [InlineData("/api")]
    [InlineData("/api/matches/not-a-guid")]
    public async Task UnknownApiAddresses_NeverFallToTheApp(string url)
    {
        // Anonim: 401 problem+json (fallback policy, Dilim 3). Giriş yapmış: 404. İkisinde de HTML yok.
        var anonymous = await _client.GetAsync(url);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        var token = _factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(Guid.NewGuid(), roles: []).Value;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var authenticated = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("application/problem+json", anonymous.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NotFound, authenticated.StatusCode);
        Assert.NotEqual("text/html", authenticated.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ApiEndpoints_StillAnswerAsBefore()
    {
        var response = await _client.GetAsync("/api/locations/provinces");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    private static string Card(string html, string property) =>
        WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html, $"property=\"og:{property}\" content=\"([^\"]*)\"").Groups[1].Value);

    [GeneratedRegex("<script src=\"(?<src>_framework/blazor\\.webassembly[^\"]*\\.js)\"")]
    private static partial Regex ScriptSource();
}
