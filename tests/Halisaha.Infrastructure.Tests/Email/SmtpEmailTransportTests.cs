using Halisaha.Infrastructure.Email;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Halisaha.Infrastructure.Tests.Email;

public class SmtpEmailTransportTests
{
    [Fact]
    public async Task SendsTheMail_OverARealSmtpConversation()
    {
        await using var server = new TinySmtpServer();
        var transport = new SmtpEmailTransport(Options.Create(EmailTestData.Options(port: server.Port)));

        await transport.SendAsync(EmailTestData.Message(to: "mert@example.test"), CancellationToken.None);

        var raw = await server.Received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var mail = MimeMessage.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(raw)));
        Assert.Equal("mert@example.test", Assert.IsType<MailboxAddress>(Assert.Single(mail.To)).Address);
        Assert.Equal("Topçu Lazım parolanı sıfırla", mail.Subject);
        Assert.Equal(["EHLO", "MAIL", "RCPT", "DATA", "QUIT"], server.Commands);
    }

    [Fact]
    public async Task StartTls_RefusesAServerThatCannotEncrypt() // parola ve bağlantı düz metin gitmesin
    {
        await using var server = new TinySmtpServer();
        var transport = new SmtpEmailTransport(Options.Create(EmailTestData.Options(port: server.Port, security: SmtpOptions.StartTls)));

        await Assert.ThrowsAnyAsync<Exception>(() => transport.SendAsync(EmailTestData.Message(), CancellationToken.None));
        Assert.DoesNotContain("DATA", server.Commands);
    }

    [Theory]
    [InlineData(SmtpOptions.StartTls, SecureSocketOptions.StartTls)]
    [InlineData(SmtpOptions.SslOnConnect, SecureSocketOptions.SslOnConnect)]
    [InlineData(SmtpOptions.None, SecureSocketOptions.None)]
    public void SecurityModes(string setting, SecureSocketOptions expected) =>
        Assert.Equal(expected, SmtpEmailTransport.SocketOptions(setting));
}
