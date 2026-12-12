using MailKit.Net.Smtp;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Email;

/// <summary>
/// Kuyruktaki mailleri sırayla gönderir (Dilim 23a). Bir mail gönderilemezse log'a yazılır ve sıradakine geçilir: tek bir
/// hatalı adres ya da SMTP kesintisi kuyruğu durdurmaz. Yeniden deneme yok (kullanıcı yeniden ister). Log'a alıcının
/// adresi yazılmaz (KVKK: log'lar kişisel veri deposu olmasın), yalnızca mailin türü ve hatanın türü.
/// </summary>
internal sealed partial class EmailDispatchService(EmailQueue queue, IEmailTransport transport, ILogger<EmailDispatchService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in queue.ReadAllAsync(stoppingToken))
            {
                await SendOneAsync(message, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Uygulama kapanıyor; kuyrukta kalanlar kaybolur (kabul edilen sınır, EmailQueue).
        }
    }

    internal async Task SendOneAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await transport.SendAsync(message, cancellationToken);
            LogSent(message.Kind);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Mesajı değil türü: SMTP hata mesajları alıcının adresini içerebilir.
            var status = exception is SmtpCommandException command ? (int)command.StatusCode : (int?)null;
            LogFailed(message.Kind, exception.GetType().Name, status);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sent a {Kind} email.")]
    private partial void LogSent(string kind);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Sending a {Kind} email failed ({ErrorType}, SMTP status {SmtpStatus}). In Development, is Mailpit running (docker compose up -d mailpit)?")]
    private partial void LogFailed(string kind, string errorType, int? smtpStatus);
}
