using Halisaha.Infrastructure.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Tests.Email;

/// <summary>Dilim 23a: eksik ya da güvensiz e-posta ayarıyla uygulama açılmaz; şifresiz SMTP yalnızca Development'ta.</summary>
public class EmailRegistrationTests
{
    private static ServiceProvider Build(Action<EmailOptions> change, bool allowInsecure = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
        services.AddEmail(options =>
        {
            var valid = EmailTestData.Options(port: 587, security: SmtpOptions.StartTls);
            (options.PublicBaseUrl, options.FromAddress, options.SupportAddress, options.FromName, options.Smtp) =
                (valid.PublicBaseUrl, valid.FromAddress, valid.SupportAddress, valid.FromName, valid.Smtp);
            change(options);
        }, allowInsecure);
        return services.BuildServiceProvider();
    }

    private static string Refusal(ServiceProvider provider) =>
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<EmailOptions>>().Value).Message;

    [Fact]
    public void ValidSettings_SendOverSmtp()
    {
        using var provider = Build(_ => { });

        Assert.IsType<SmtpEmailTransport>(provider.GetRequiredService<IEmailTransport>());
        Assert.Equal(SmtpOptions.StartTls, provider.GetRequiredService<IOptions<EmailOptions>>().Value.Smtp.Security);
    }

    [Fact]
    public void WithoutAHost_TheAppDoesNotStart()
    {
        using var provider = Build(o => o.Smtp.Host = " ");

        Assert.Contains("Email:Smtp:Host is required", Refusal(provider), StringComparison.Ordinal);
    }

    [Fact]
    public void PlainSmtp_IsAllowedOnlyInDevelopment()
    {
        using (var development = Build(o => o.Smtp.Security = SmtpOptions.None, allowInsecure: true))
        {
            Assert.Equal(SmtpOptions.None, development.GetRequiredService<IOptions<EmailOptions>>().Value.Smtp.Security);
        }

        using var production = Build(o => o.Smtp.Security = SmtpOptions.None);
        Assert.Contains("None is allowed only in Development", Refusal(production), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost:7219")]
    [InlineData("ftp://halisaha.test")]
    public void TheLinkRoot_MustBeAnAbsoluteWebAddress(string publicBaseUrl)
    {
        using var provider = Build(o => o.PublicBaseUrl = publicBaseUrl);

        Assert.Contains("PublicBaseUrl", Refusal(provider), StringComparison.Ordinal);
    }

    [Fact]
    public void AnHttpLinkRoot_IsAllowedOnlyInDevelopment() // sıfırlama token'ı ağda düz metin giderdi
    {
        using (var development = Build(o => o.PublicBaseUrl = "http://localhost:5243", allowInsecure: true))
        {
            Assert.Equal("http://localhost:5243", development.GetRequiredService<IOptions<EmailOptions>>().Value.PublicBaseUrl);
        }

        using var production = Build(o => o.PublicBaseUrl = "http://halisaha.test");
        Assert.Contains("PublicBaseUrl must be https", Refusal(production), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("destek")]
    public void TheSupportAddress_MustBeAnAddress(string supportAddress)
    {
        using var provider = Build(o => o.SupportAddress = supportAddress);

        Assert.Contains("SupportAddress", Refusal(provider), StringComparison.Ordinal);
    }

    [Fact]
    public void TheSuspensionMailer_IsRegistered()
    {
        using var provider = Build(_ => { });

        Assert.NotNull(provider.GetRequiredService<Halisaha.Application.Abstractions.Email.ISuspensionMailer>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("halisaha")]
    public void TheSender_MustBeAnAddress(string fromAddress)
    {
        using var provider = Build(o => o.FromAddress = fromAddress);

        Assert.Contains("FromAddress", Refusal(provider), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownSecurityMode_IsRefused()
    {
        using var provider = Build(o => o.Smtp.Security = "Tls");

        Assert.Contains("Email:Smtp:Security", Refusal(provider), StringComparison.Ordinal);
    }
}
