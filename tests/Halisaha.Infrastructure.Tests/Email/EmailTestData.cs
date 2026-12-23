using Halisaha.Infrastructure.Email;

namespace Halisaha.Infrastructure.Tests.Email;

internal static class EmailTestData
{
    public static EmailOptions Options(int port = 1025, string security = SmtpOptions.None) => new()
    {
        PublicBaseUrl = "https://halisaha.test",
        FromAddress = "no-reply@halisaha.test",
        SupportAddress = "destek@halisaha.test",
        FromName = "Sahaya Gel",
        Smtp = new SmtpOptions { Host = "127.0.0.1", Port = port, Security = security, TimeoutSeconds = 5 },
    };

    public static EmailMessage Message(string to = "mert@example.test", string subject = "Sahaya Gel parolanı sıfırla") =>
        new("password-reset", to, "Mert", subject, "Merhaba Mert, bağlantı: https://halisaha.test/x", "<p>Merhaba Mert</p>");
}
