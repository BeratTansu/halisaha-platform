using System.Net;
using System.Text.RegularExpressions;
using Halisaha.Api.Hosting;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;

namespace Halisaha.Api.Tests.Hosting;

[Collection(ApiCollection.Name)]
public sealed class AndroidAppLinksTests(ApiFixture fixture)
{
    private const string Url = "/.well-known/assetlinks.json";

    [Fact]
    public async Task WithoutAFingerprint_ThereIsNoFile_NotTheAppsPage()
    {
        using var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task TheFile_NamesTheAppAndItsKeys()
    {
        await using var factory = fixture.CreateFactory(b => b.UseSetting(AndroidAppLinks.FingerprintsSetting, "AA:BB, CC:DD"));
        using var client = factory.CreateClient();

        var response = await client.GetAsync(Url);

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            """[{"relation":["delegate_permission/common.handle_all_urls"],"target":{"namespace":"android_app","package_name":"tr.com.topculazim.app","sha256_cert_fingerprints":["AA:BB","CC:DD"]}}]""",
            await response.Content.ReadAsStringAsync());
    }

    /// <summary>Mobil proje bu çözümde derlenmiyor (Android araçları ister): dosyasından okunur.</summary>
    [Fact]
    public void TheMobileProject_HasTheSameId_AndTheProductsName()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Halisaha.slnx")))
        {
            root = root.Parent;
        }

        var folder = Path.Combine(root!.FullName, "src", "Halisaha.Mobile");
        var project = File.ReadAllText(Path.Combine(folder, "Halisaha.Mobile.csproj"));
        Assert.Contains($"<ApplicationTitle>{Halisaha.Web.Brand.Name}</ApplicationTitle>", project);
        Assert.Contains($"<title>{Halisaha.Web.Brand.Name}</title>", File.ReadAllText(Path.Combine(folder, "wwwroot", "index.html")));
        // Çerçevenin bileşeni typeof ile verilirse Release'deki kırpma kurucusunu atar ve uygulama açılışta hata verir.
        Assert.DoesNotContain("typeof(HeadOutlet)", File.ReadAllText(Path.Combine(folder, "MobileApp.cs")), StringComparison.Ordinal);
        Assert.Equal(AndroidAppLinks.PackageName, Regex.Match(project, "<ApplicationId>(.+)</ApplicationId>").Groups[1].Value);
    }
}
