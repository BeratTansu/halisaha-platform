using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Email;

/// <summary>
/// SMTP ile gönderim (MailKit). Sağlayıcıdan bağımsız: Mailpit (geliştirme), Brevo ya da başka bir sağlayıcı yalnızca
/// ayarla değişir. Her mail için yeni bağlantı: trafik düşük (parola sıfırlama), bağlantı havuzu gereksiz karmaşıklık.
/// </summary>
internal sealed class SmtpEmailTransport(IOptions<EmailOptions> options) : IEmailTransport
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var smtp = settings.Smtp;

        using var client = new SmtpClient { Timeout = (int)TimeSpan.FromSeconds(smtp.TimeoutSeconds).TotalMilliseconds };
        await client.ConnectAsync(smtp.Host, smtp.Port, SocketOptions(smtp.Security), cancellationToken);
        if (!string.IsNullOrEmpty(smtp.Username))
        {
            await client.AuthenticateAsync(smtp.Username, smtp.Password ?? string.Empty, cancellationToken);
        }

        await client.SendAsync(new SendRequest(MimeMessages.Create(settings, message)), cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }

    // None, sunucu STARTTLS sunsa bile şifrelemeyi açmaz (Mailpit'e düz bağlantı); StartTls sunucu sunmazsa bağlanmaz.
    internal static SecureSocketOptions SocketOptions(string security) => security switch
    {
        SmtpOptions.StartTls => SecureSocketOptions.StartTls,
        SmtpOptions.SslOnConnect => SecureSocketOptions.SslOnConnect,
        SmtpOptions.None => SecureSocketOptions.None,
        _ => throw new InvalidOperationException($"Unknown SMTP security '{security}'."),
    };
}
