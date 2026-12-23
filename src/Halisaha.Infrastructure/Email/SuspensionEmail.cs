using System.Net;
using Halisaha.Application.Abstractions.Email;

namespace Halisaha.Infrastructure.Email;

/// <summary>
/// Askı maillerinin metni (Dilim 26 Parti 2, D4 ve D5). Sebep yazılmaz: kişi yalnızca hesabının askıda olduğunu ve itiraz adresini öğrenir
/// (iç not ve bildirimler admin'de kalır). Kaldırılınca giriş bağlantısı.
/// </summary>
internal static class SuspensionEmail
{
    public const string SuspendedKind = "account-suspended";
    public const string LiftedKind = "account-restored";

    public static EmailMessage Compose(string publicBaseUrl, string supportAddress, SuspensionContact contact, SuspensionMail mail)
    {
        ArgumentNullException.ThrowIfNull(contact);
        return mail switch
        {
            SuspensionMail.Suspended => Suspended(supportAddress, contact),
            SuspensionMail.Lifted => Lifted(publicBaseUrl, supportAddress, contact),
            _ => throw new ArgumentOutOfRangeException(nameof(mail), mail, "Unknown suspension mail."),
        };
    }

    private static EmailMessage Suspended(string supportAddress, SuspensionContact contact)
    {
        var text =
            $"Merhaba {contact.FirstName},\n\n" +
            $"{ProductName.Value} hesabın askıya alındı. Askı sürdükçe giriş yapamazsın; profilin diğer oyunculara görünmez.\n\n" +
            "Başlamamış maçların için: açtığın maçlar iptal edildi, katıldığın maçlardan çıktın. Geçmiş maçların olduğu gibi duruyor.\n\n" +
            $"Bunun bir hata olduğunu düşünüyorsan {supportAddress} adresine yazabilirsin.\n\n" +
            ProductName.Value;

        var name = WebUtility.HtmlEncode(contact.FirstName);
        var support = WebUtility.HtmlEncode(supportAddress);
        var html =
            Open +
            $"<p>Merhaba {name},</p>" +
            $"<p>{ProductName.Value} hesabın askıya alındı. Askı sürdükçe giriş yapamazsın; profilin diğer oyunculara görünmez.</p>" +
            "<p>Başlamamış maçların için: açtığın maçlar iptal edildi, katıldığın maçlardan çıktın. Geçmiş maçların olduğu gibi duruyor.</p>" +
            $"<p>Bunun bir hata olduğunu düşünüyorsan <a href=\"mailto:{support}\">{support}</a> adresine yazabilirsin.</p>" +
            Close;

        return new EmailMessage(SuspendedKind, contact.Email, contact.FirstName, $"{ProductName.Value} hesabın askıya alındı", text, html);
    }

    private static EmailMessage Lifted(string publicBaseUrl, string supportAddress, SuspensionContact contact)
    {
        var link = $"{publicBaseUrl.TrimEnd('/')}/login";
        var text =
            $"Merhaba {contact.FirstName},\n\n" +
            $"{ProductName.Value} hesabının askısı kaldırıldı; yeniden giriş yapabilirsin:\n\n" +
            $"{link}\n\n" +
            "Profilin, arkadaşların ve geçmiş maçların olduğu gibi duruyor. Askı sırasında iptal edilen maçlar geri gelmez.\n\n" +
            $"Sorun olursa {supportAddress} adresine yazabilirsin.\n\n" +
            ProductName.Value;

        var name = WebUtility.HtmlEncode(contact.FirstName);
        var href = WebUtility.HtmlEncode(link);
        var support = WebUtility.HtmlEncode(supportAddress);
        var html =
            Open +
            $"<p>Merhaba {name},</p>" +
            $"<p>{ProductName.Value} hesabının askısı kaldırıldı; yeniden giriş yapabilirsin.</p>" +
            $"<p><a href=\"{href}\" style=\"display:inline-block;padding:12px 20px;background:#16a34a;color:#fff;text-decoration:none;border-radius:8px;font-weight:bold\">Giriş yap</a></p>" +
            "<p>Profilin, arkadaşların ve geçmiş maçların olduğu gibi duruyor. Askı sırasında iptal edilen maçlar geri gelmez.</p>" +
            $"<p>Sorun olursa <a href=\"mailto:{support}\">{support}</a> adresine yazabilirsin.</p>" +
            Close;

        return new EmailMessage(LiftedKind, contact.Email, contact.FirstName, $"{ProductName.Value} hesabın yeniden açık", text, html);
    }

    private const string Open = "<!DOCTYPE html><html lang=\"tr\"><body style=\"font-family:Arial,sans-serif;line-height:1.5;color:#111\">";
    private const string Close = "<p>" + ProductName.Value + "</p></body></html>";
}
