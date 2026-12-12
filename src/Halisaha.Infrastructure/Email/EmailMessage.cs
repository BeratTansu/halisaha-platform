namespace Halisaha.Infrastructure.Email;

/// <summary>
/// Gönderilecek bir mail (Dilim 23a): alıcı, konu, düz metin ve HTML gövde. <paramref name="Kind"/> log'lar için (ör.
/// <c>password-reset</c>): log'a alıcının adresi değil türü yazılır.
/// </summary>
public sealed record EmailMessage(string Kind, string To, string? ToName, string Subject, string TextBody, string HtmlBody);

/// <summary>
/// Maili gerçekten gönderen taraf. Üretimde SMTP (<see cref="SmtpEmailTransport"/>); testler kaydeden bir sahte koyar.
/// Yalnızca arka plandaki gönderici çağırır (<see cref="EmailDispatchService"/>): bir isteğin cevabı mailin gitmesini
/// beklemez.
/// </summary>
public interface IEmailTransport
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
