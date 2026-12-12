using Halisaha.Application.Abstractions.Email;
using Halisaha.Application.Abstractions.Identity;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakePasswordResetMailer(CallLog log) : IPasswordResetMailer
{
    public List<PasswordResetTicket> Sent { get; } = [];

    public void Send(PasswordResetTicket ticket)
    {
        log.Record("mailer.send");
        Sent.Add(ticket);
    }
}
