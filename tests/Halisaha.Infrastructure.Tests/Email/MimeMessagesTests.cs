using Halisaha.Infrastructure.Email;
using MimeKit;

namespace Halisaha.Infrastructure.Tests.Email;

public class MimeMessagesTests
{
    [Fact]
    public void FromTheSettings_ToTheRecipient_WithTextAndHtml()
    {
        var mime = MimeMessages.Create(EmailTestData.Options(), EmailTestData.Message());

        var from = Assert.IsType<MailboxAddress>(Assert.Single(mime.From));
        Assert.Equal(("Topçu Lazım", "no-reply@halisaha.test"), (from.Name, from.Address));
        var to = Assert.IsType<MailboxAddress>(Assert.Single(mime.To));
        Assert.Equal(("Mert", "mert@example.test"), (to.Name, to.Address));
        Assert.Equal("Topçu Lazım parolanı sıfırla", mime.Subject);
        Assert.Equal("Merhaba Mert, bağlantı: https://halisaha.test/x", mime.TextBody);
        Assert.Equal("<p>Merhaba Mert</p>", mime.HtmlBody);
        Assert.IsType<MultipartAlternative>(mime.Body); // istemci HTML gösteremiyorsa düz metni gösterir
    }

    [Fact]
    public void TurkishLettersSurviveTheTrip() // konu başlığı ASCII değil: MIME kodlaması (RFC 2047) bozulmamalı
    {
        using var stream = new MemoryStream();
        MimeMessages.Create(EmailTestData.Options(), EmailTestData.Message(subject: "Şifreni değiştir, Ömer")).WriteTo(stream);
        stream.Position = 0;

        Assert.Equal("Şifreni değiştir, Ömer", MimeMessage.Load(stream).Subject);
    }
}
