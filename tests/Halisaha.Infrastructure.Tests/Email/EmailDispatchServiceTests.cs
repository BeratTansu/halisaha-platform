using Halisaha.Infrastructure.Email;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Tests.Email;

/// <summary>Dilim 23a: kuyruktaki mailler arka planda sırayla gider; biri başarısız olursa sıradaki yine gider ve log'da adres yok.</summary>
public class EmailDispatchServiceTests
{
    private sealed class ScriptedTransport(params string[] failFor) : IEmailTransport
    {
        public List<string> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (failFor.Contains(message.To))
            {
                throw new InvalidOperationException($"Mailbox <{message.To}> rejected.");
            }

            lock (Sent)
            {
                Sent.Add(message.To);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries)
            {
                Entries.Add((logLevel, formatter(state, exception) + (exception is null ? "" : " " + exception)));
            }
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task QueuedMails_AreSentInOrder_AndAFailureDoesNotStopTheNext()
    {
        var queue = new EmailQueue();
        var transport = new ScriptedTransport(failFor: "bozuk@example.test");
        var logger = new ListLogger<EmailDispatchService>();
        using var service = new EmailDispatchService(queue, transport, logger);
        await service.StartAsync(CancellationToken.None);

        Assert.True(queue.TryEnqueue(EmailTestData.Message(to: "ahmet@example.test")));
        Assert.True(queue.TryEnqueue(EmailTestData.Message(to: "bozuk@example.test")));
        Assert.True(queue.TryEnqueue(EmailTestData.Message(to: "mert@example.test")));
        await WaitUntilAsync(() => transport.Sent.Count == 2);
        await service.StopAsync(CancellationToken.None);

        Assert.Equal(["ahmet@example.test", "mert@example.test"], transport.Sent);
        var failure = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("password-reset", failure.Text, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException", failure.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("bozuk@", failure.Text, StringComparison.Ordinal); // KVKK: log'da alıcı yok
    }

    [Fact]
    public void AFullQueue_RefusesInsteadOfWaiting() // istek, kuyruk boşalsın diye beklemez
    {
        var queue = new EmailQueue();
        for (var i = 0; i < EmailQueue.Capacity; i++)
        {
            Assert.True(queue.TryEnqueue(EmailTestData.Message()));
        }

        Assert.False(queue.TryEnqueue(EmailTestData.Message()));
    }
}
