using Halisaha.Application.Abstractions.Email;
using Halisaha.Infrastructure.Email;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Tests.Email;

/// <summary>Dilim 26 Parti 2 (D4, D5): askı mailleri sebep söylemez; itiraz adresini ve kaldırılınca giriş bağlantısını verir.</summary>
public class SuspensionEmailTests
{
    private static readonly SuspensionContact Mert = new("mert@example.test", "Mert");

    [Fact]
    public void Suspended_SaysOnlyThatItIsSuspended_WhatHappenedToUpcomingMatches_AndWhereToAppeal()
    {
        var mail = SuspensionEmail.Compose("https://halisaha.test", "destek@halisaha.test", Mert, SuspensionMail.Suspended);

        Assert.Equal(("account-suspended", "mert@example.test", "Mert", "Topçu Lazım hesabın askıya alındı"), (mail.Kind, mail.To, mail.ToName, mail.Subject));
        foreach (var body in new[] { mail.TextBody, mail.HtmlBody })
        {
            Assert.Contains("Merhaba Mert", body, StringComparison.Ordinal);
            Assert.Contains("askıya alındı", body, StringComparison.Ordinal);
            Assert.Contains("açtığın maçlar iptal edildi", body, StringComparison.Ordinal);
            Assert.Contains("destek@halisaha.test", body, StringComparison.Ordinal);
            Assert.DoesNotContain("bildir", body, StringComparison.OrdinalIgnoreCase); // sebep ve bildirimler admin'de kalır (D4)
            Assert.DoesNotContain("/login", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Lifted_GivesTheSignInLink_AndSaysCancelledMatchesDoNotComeBack()
    {
        var mail = SuspensionEmail.Compose("https://halisaha.test/", "destek@halisaha.test", Mert, SuspensionMail.Lifted);

        Assert.Equal(("account-restored", "Topçu Lazım hesabın yeniden açık"), (mail.Kind, mail.Subject));
        foreach (var body in new[] { mail.TextBody, mail.HtmlBody })
        {
            Assert.Contains("https://halisaha.test/login", body, StringComparison.Ordinal);
            Assert.Contains("iptal edilen maçlar geri gelmez", body, StringComparison.Ordinal);
            Assert.Contains("destek@halisaha.test", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheNameIsEncoded_InTheHtml()
    {
        var mail = SuspensionEmail.Compose("https://halisaha.test", "destek@halisaha.test", new("x@example.test", "<b>Mert</b>"), SuspensionMail.Suspended);

        Assert.Contains("&lt;b&gt;Mert&lt;/b&gt;", mail.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Mert</b>", mail.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheMailer_QueuesTheMail_WithTheSupportAddressFromTheSettings()
    {
        var queue = new EmailQueue();
        var mailer = new SuspensionMailer(Options.Create(EmailTestData.Options()), queue, NullLogger<SuspensionMailer>.Instance);

        mailer.Send(Mert, SuspensionMail.Lifted);

        await using var reading = queue.ReadAllAsync(CancellationToken.None).GetAsyncEnumerator();
        Assert.True(await reading.MoveNextAsync());
        Assert.Equal("account-restored", reading.Current.Kind);
        Assert.Contains("destek@halisaha.test", reading.Current.TextBody, StringComparison.Ordinal);
    }
}
