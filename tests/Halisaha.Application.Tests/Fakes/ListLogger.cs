using Microsoft.Extensions.Logging;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Yazılan log satırlarını (biçimlenmiş mesaj) toplar: admin işlem kaydının içeriği test edilir.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
}
