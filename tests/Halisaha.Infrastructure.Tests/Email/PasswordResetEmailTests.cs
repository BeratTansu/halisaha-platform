using Halisaha.Application.Abstractions.Identity;
using Halisaha.Infrastructure.Email;

namespace Halisaha.Infrastructure.Tests.Email;

public class PasswordResetEmailTests
{
    private static readonly Guid MertId = Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");

    private static PasswordResetTicket Ticket(string firstName = "Mert", string token = "abc-DEF_123") =>
        new(MertId, "mert@example.test", firstName, token);

    [Fact]
    public void TheLink_GoesToTheResetPage_WithTheUserIdNotTheAddress()
    {
        var link = PasswordResetEmail.Link("https://halisaha.test/", Ticket());

        Assert.Equal($"https://halisaha.test/reset-password?user={MertId:D}&token=abc-DEF_123", link);
        Assert.DoesNotContain("mert@", link, StringComparison.Ordinal); // adres kişisel veri: geçmişe ve log'a girmesin
    }

    [Fact]
    public void ATokenWithSpecialCharacters_IsEscaped() =>
        Assert.EndsWith("token=a%2Bb%2Fc%3D", PasswordResetEmail.Link("https://halisaha.test", Ticket(token: "a+b/c=")), StringComparison.Ordinal);

    [Fact]
    public void TheMail_GreetsMert_AndSaysHowLongTheLinkLasts()
    {
        var mail = PasswordResetEmail.Compose("https://halisaha.test", Ticket());

        Assert.Equal(("password-reset", "mert@example.test", "Mert", "Topçu Lazım parolanı sıfırla"), (mail.Kind, mail.To, mail.ToName, mail.Subject));
        var link = PasswordResetEmail.Link("https://halisaha.test", Ticket());
        foreach (var (body, expectedLink) in new[] { (mail.TextBody, link), (mail.HtmlBody, System.Net.WebUtility.HtmlEncode(link)) })
        {
            Assert.Contains("Merhaba Mert", body, StringComparison.Ordinal);
            Assert.Contains(expectedLink, body, StringComparison.Ordinal); // HTML'de & → &amp;
            Assert.Contains("30 dakika", body, StringComparison.Ordinal);
            Assert.Contains("yok sayabilirsin", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AName_CannotInjectHtml() // ad kullanıcıdan gelir
    {
        var mail = PasswordResetEmail.Compose("https://halisaha.test", Ticket(firstName: "<a href=\"https://kotu.test\">Mert</a>"));

        Assert.DoesNotContain("<a href=\"https://kotu.test\"", mail.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;a href=", mail.HtmlBody, StringComparison.Ordinal);
    }
}
