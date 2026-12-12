using Halisaha.Application.Abstractions.Email;
using Halisaha.Application.Abstractions.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Email;

/// <summary>Sıfırlama mailini kuruyor ve sıraya koyuyor (Dilim 23a); gönderim <see cref="EmailDispatchService"/>'te.</summary>
internal sealed partial class PasswordResetMailer(IOptions<EmailOptions> options, EmailQueue queue, ILogger<PasswordResetMailer> logger)
    : IPasswordResetMailer
{
    public void Send(PasswordResetTicket ticket)
    {
        if (!queue.TryEnqueue(PasswordResetEmail.Compose(options.Value.PublicBaseUrl, ticket)))
        {
            LogQueueFull();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The email queue is full; a password-reset email was dropped.")]
    private partial void LogQueueFull();
}
