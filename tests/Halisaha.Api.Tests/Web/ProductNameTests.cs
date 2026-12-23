using Halisaha.Api.Tests.Fixtures;
using Halisaha.Infrastructure.Email;
using Halisaha.Web;
using Halisaha.Web.Legal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.Tests.Web;

/// <summary>
/// Ürün adı üç yerde yazılı (Dilim 28): Web'in <see cref="Brand"/>'i, sunucunun mailleri ve index.html (derlenen kod okuyamaz).
/// Biri değişip diğeri kalırsa Mert, tanımadığı bir isimden parola sıfırlama maili alırdı.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ProductNameTests(ApiFixture fixture)
{
    [Fact]
    public async Task TheApp_TheMails_AndTheFirstPage_CarryTheSameName()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseStaticWebAssets());
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/");
        var mail = factory.Services.GetRequiredService<IOptions<EmailOptions>>().Value;

        Assert.Contains($"<title>{Brand.Name}</title>", html, StringComparison.Ordinal);
        Assert.Contains($"{Brand.Name} yükleniyor…", html, StringComparison.Ordinal);
        Assert.Equal(Brand.Name, mail.FromName);              // appsettings.json
        Assert.Equal(Brand.Name, new EmailOptions().FromName); // maillerin metnindeki ad
        Assert.Equal(Brand.Name, LegalText.Product);
    }

    [Fact]
    public async Task TheNamesThatKeepSessionsAndLinksAlive_DidNotChange()
    {
        // Ad değişirken bunlar değişseydi herkesin oturumu düşer, gönderilmiş bağlantılar geçersiz olurdu.
        await using var factory = fixture.CreateFactory(_ => { });

        Assert.Equal("__Secure-halisaha_refresh", Halisaha.Api.Authentication.RefreshTokenCookie.Name);
        Assert.Equal("halisaha-api", factory.Services.GetRequiredService<IOptions<Halisaha.Infrastructure.Authentication.JwtOptions>>().Value.Issuer);
        Assert.Equal("Halisaha", factory.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.DataProtection.DataProtectionOptions>>().Value.ApplicationDiscriminator);
    }
}
