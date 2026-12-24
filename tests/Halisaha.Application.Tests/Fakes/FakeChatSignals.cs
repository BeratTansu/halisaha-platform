using Halisaha.Application.Abstractions.Chat;

namespace Halisaha.Application.Tests.Fakes;

internal sealed class FakeChatSignals : IChatSignals
{
    public List<(IReadOnlyCollection<Guid> Recipients, ChatSignal Signal)> Sent { get; } = [];

    /// <summary>Doluysa her gönderim bununla düşer.</summary>
    public Exception? Failure { get; set; }

    public Task SendAsync(IReadOnlyCollection<Guid> recipients, ChatSignal signal)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Sent.Add((recipients, signal));
        return Task.CompletedTask;
    }
}
