using Halisaha.Application.Abstractions.Email;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeSuspensionMailer(CallLog log) : ISuspensionMailer
{
    public FakeSuspensionMailer() : this(new CallLog())
    {
    }

    public List<(SuspensionContact Contact, SuspensionMail Mail)> Sent { get; } = [];

    public void Send(SuspensionContact contact, SuspensionMail mail)
    {
        log.Record($"mailer.send {mail}");
        Sent.Add((contact, mail));
    }
}
