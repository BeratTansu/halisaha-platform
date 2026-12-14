using Halisaha.Application.Abstractions.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Email;

/// <summary>Askı maillerini kuruyor ve sıraya koyuyor (Dilim 26 Parti 2); gönderim <see cref="EmailDispatchService"/>'te.</summary>
internal sealed partial class SuspensionMailer(IOptions<EmailOptions> options, EmailQueue queue, ILogger<SuspensionMailer> logger)
    : ISuspensionMailer
{
    public void Send(SuspensionContact contact, SuspensionMail mail)
    {
        var settings = options.Value;
        if (!queue.TryEnqueue(SuspensionEmail.Compose(settings.PublicBaseUrl, settings.SupportAddress, contact, mail)))
        {
            LogQueueFull(mail);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The email queue is full; a {Mail} suspension email was dropped.")]
    private partial void LogQueueFull(SuspensionMail mail);
}
