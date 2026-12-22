using Halisaha.Application.Abstractions.Email;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Halisaha.Infrastructure.Email;

public static class EmailRegistration
{
    /// <summary>
    /// E-posta gönderimi (Dilim 23a): kuyruk, arka plan göndericisi, SMTP. Ayarların nereden geldiğini çağıran bilir (Api:
    /// <c>Email</c> bölümü). <paramref name="allowInsecure"/> yalnızca Development'ta doğru: şifresiz SMTP (Mailpit) ve
    /// http bağlantı kökü. Sıfırlama bağlantısı http ile açılırsa token ağda düz metin gider.
    /// Ayarlar uygulama açılırken doğrulanır.
    /// </summary>
    public static IServiceCollection AddEmail(
        this IServiceCollection services, Action<EmailOptions> configure, bool allowInsecure = false)
    {
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<EmailOptions>()
            .Configure(configure)
            .Validate(o => Uri.TryCreate(o.PublicBaseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp),
                $"{EmailOptions.SectionName}:PublicBaseUrl must be an absolute http(s) address.")
            .Validate(o => allowInsecure || o.PublicBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase),
                $"{EmailOptions.SectionName}:PublicBaseUrl must be https (http is allowed only in Development).")
            .Validate(o => IsAddress(o.FromAddress), $"{EmailOptions.SectionName}:FromAddress must be an email address.")
            .Validate(o => IsAddress(o.SupportAddress), $"{EmailOptions.SectionName}:SupportAddress must be an email address.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Smtp.Host), $"{EmailOptions.SectionName}:Smtp:Host is required.")
            .Validate(o => o.Smtp.Port is >= 1 and <= 65535, $"{EmailOptions.SectionName}:Smtp:Port must be between 1 and 65535.")
            .Validate(o => o.Smtp.TimeoutSeconds is >= 1 and <= 120, $"{EmailOptions.SectionName}:Smtp:TimeoutSeconds must be between 1 and 120.")
            .Validate(o => o.Smtp.Security is SmtpOptions.StartTls or SmtpOptions.SslOnConnect || (o.Smtp.Security is SmtpOptions.None && allowInsecure),
                $"{EmailOptions.SectionName}:Smtp:Security must be StartTls or SslOnConnect (None is allowed only in Development).")
            .ValidateOnStart();

        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
        services.AddHostedService<EmailDispatchService>();
        services.AddSingleton<IPasswordResetMailer, PasswordResetMailer>();
        services.AddSingleton<ISuspensionMailer, SuspensionMailer>();
        return services;
    }

    private static bool IsAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value) && MailboxAddress.TryParse(value, out var address) && address.Address.Contains('@', StringComparison.Ordinal);
}
