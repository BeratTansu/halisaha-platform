using FluentValidation;
using Halisaha.Application.Abstractions.Identity;
using Halisaha.Application.Commands.PasswordReset;
using Halisaha.Application.Tests.Fakes;

namespace Halisaha.Application.Tests.Commands.PasswordReset;

/// <summary>
/// Dilim 23a, Karar 29: hesap olsa da olmasa da handler sessiz biter (uç 202); hesap varsa mail sıraya girer. Adres başına
/// sınır hesaba bakmadan önce: sınıra takılan istek hesabın varlığı hakkında da bir şey öğrenmez.
/// </summary>
public class RequestPasswordResetHandlerTests
{
    private static readonly PasswordResetTicket MertsTicket =
        new(Guid.Parse("5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), "mert@example.test", "Mert", "signed-token");

    private readonly CallLog _log = new();
    private readonly FakeIdentityService _identity;
    private readonly FakePasswordResetThrottle _throttle;
    private readonly FakePasswordResetMailer _mailer;

    public RequestPasswordResetHandlerTests()
    {
        _identity = new FakeIdentityService(_log, new FakeUnitOfWork(_log));
        _throttle = new FakePasswordResetThrottle(_log);
        _mailer = new FakePasswordResetMailer(_log);
    }

    private readonly FakeUserQueries _users = new();

    private RequestPasswordResetHandler Handler => new(new RequestPasswordResetCommandValidator(), _throttle, _identity, _users, _mailer);

    [Fact]
    public async Task ASuspendedAccount_GetsNoMail_AndTheSameSilentAnswer()
    {
        _identity.ResetTicket = MertsTicket;
        _users.Suspended.Add(MertsTicket.UserId);

        await Handler.HandleAsync(new RequestPasswordResetCommand("mert@example.test"), CancellationToken.None);

        Assert.Empty(_mailer.Sent);
    }

    [Fact]
    public async Task KnownAddress_TheLinkIsQueuedForMert()
    {
        _identity.ResetTicket = MertsTicket;

        await Handler.HandleAsync(new RequestPasswordResetCommand("mert@example.test"), CancellationToken.None);

        Assert.Equal(MertsTicket, Assert.Single(_mailer.Sent));
        Assert.Equal(["throttle.acquire", "identity.create_reset (outside transaction)", "mailer.send"], _log.Calls);
    }

    [Fact]
    public async Task UnknownAddress_EndsQuietly_WithNoMail()
    {
        _identity.ResetTicket = null;

        await Handler.HandleAsync(new RequestPasswordResetCommand("kimse@example.test"), CancellationToken.None);

        Assert.Empty(_mailer.Sent);
        Assert.Equal(["throttle.acquire", "identity.create_reset (outside transaction)"], _log.Calls);
    }

    [Fact]
    public async Task SecondRequestInTheWindow_SendsNothing_AndDoesNotEvenLookTheAccountUp()
    {
        _identity.ResetTicket = MertsTicket;
        await Handler.HandleAsync(new RequestPasswordResetCommand("mert@example.test"), CancellationToken.None);

        await Handler.HandleAsync(new RequestPasswordResetCommand("  MERT@example.test "), CancellationToken.None);

        Assert.Single(_mailer.Sent);
        Assert.Equal(["MERT@EXAMPLE.TEST", "MERT@EXAMPLE.TEST"], _throttle.Asked); // aynı kişi, yazılışı farklı
        Assert.Equal("throttle.acquire", _log.Calls[^1]);
    }

    [Fact]
    public async Task TheAddressIsTrimmed_BeforeTheLookup()
    {
        await Handler.HandleAsync(new RequestPasswordResetCommand("  mert@example.test  "), CancellationToken.None);

        Assert.Equal("mert@example.test", _identity.ReceivedEmail);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("mert")]
    public async Task NotAnAddress_Is400_BeforeAnythingElse(string email)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handler.HandleAsync(new RequestPasswordResetCommand(email), CancellationToken.None));

        Assert.Empty(_log.Calls);
    }

    [Fact]
    public void TheTokenNeverAppearsInLogs() => // record'un ToString'i log'lara girebilir
        Assert.DoesNotContain("signed-token", MertsTicket.ToString(), StringComparison.Ordinal);
}
