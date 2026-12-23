using System.Net;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Infrastructure.Identity;

namespace Halisaha.Infrastructure.Email;

/// <summary>
/// Sıfırlama mailinin metni ve bağlantısı (Dilim 23a). Bağlantı uygulamanın sayfası: <c>/reset-password?user=…&amp;token=…</c>.
/// Adreste e-posta değil kullanıcının kimliği var: adres kişisel veri, tarayıcı geçmişine ve sunucu log'larına girmesin.
/// </summary>
internal static class PasswordResetEmail
{
    public const string Kind = "password-reset";

    public static string Link(string publicBaseUrl, PasswordResetTicket ticket) =>
        $"{publicBaseUrl.TrimEnd('/')}/reset-password?user={ticket.UserId:D}&token={Uri.EscapeDataString(ticket.Token)}";

    public static EmailMessage Compose(string publicBaseUrl, PasswordResetTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var link = Link(publicBaseUrl, ticket);
        var minutes = (int)PasswordResetTokenProvider.Lifespan.TotalMinutes;

        var text =
            $"Merhaba {ticket.FirstName},\n\n" +
            $"{ProductName.Value} hesabın için parola sıfırlama isteği aldık. Yeni parolanı belirlemek için bu bağlantıyı aç:\n\n" +
            $"{link}\n\n" +
            $"Bağlantı {minutes} dakika geçerli ve bir kez kullanılabilir.\n\n" +
            "Bu isteği sen yapmadıysan bu maili yok sayabilirsin; parolan değişmez.\n\n" +
            ProductName.Value;

        var name = WebUtility.HtmlEncode(ticket.FirstName);
        var href = WebUtility.HtmlEncode(link);
        var html =
            "<!DOCTYPE html><html lang=\"tr\"><body style=\"font-family:Arial,sans-serif;line-height:1.5;color:#111\">" +
            $"<p>Merhaba {name},</p>" +
            $"<p>{ProductName.Value} hesabın için parola sıfırlama isteği aldık. Yeni parolanı belirlemek için düğmeye dokun:</p>" +
            $"<p><a href=\"{href}\" style=\"display:inline-block;padding:12px 20px;background:#16a34a;color:#fff;text-decoration:none;border-radius:8px;font-weight:bold\">Parolamı sıfırla</a></p>" +
            $"<p>Düğme çalışmazsa bu adresi tarayıcına yapıştır:<br><span style=\"word-break:break-all\">{href}</span></p>" +
            $"<p>Bağlantı {minutes} dakika geçerli ve bir kez kullanılabilir.</p>" +
            "<p>Bu isteği sen yapmadıysan bu maili yok sayabilirsin; parolan değişmez.</p>" +
            $"<p>{ProductName.Value}</p></body></html>";

        return new EmailMessage(Kind, ticket.Email, ticket.FirstName, $"{ProductName.Value} parolanı sıfırla", text, html);
    }
}
