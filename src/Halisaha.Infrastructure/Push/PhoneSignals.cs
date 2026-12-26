using System.Threading.Channels;
using Halisaha.Application.Abstractions.Phones;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Push;

/// <summary>
/// Sinyal kuyruğu: isteği işleyen kod kişiyi sıraya koyar ve döner. Bellekte; uygulama kapanırsa bekleyen sinyal kaybolur ama bildirimin kendisi
/// kaybolmaz: zilde durur ve bir sonraki sinyalde telefon onu da okur.
/// </summary>
internal sealed class PhoneSignalQueue(IOptions<PushOptions> options) : IPhoneSignals
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(
        new BoundedChannelOptions(10_000) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    public bool Enabled => !options.Value.IsEmpty;

    public ChannelReader<Guid> Reader => _channel.Reader;

    public void Notify(IEnumerable<Guid> userIds)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (!Enabled)
        {
            return;
        }

        foreach (var id in userIds)
        {
            _channel.Writer.TryWrite(id);
        }
    }
}

/// <summary>
/// Sinyalleri gönderir. İki saniye toplar: kadroya yazılan üç mesaj ya da bir maçın iptali aynı kişiye tek sinyal olur, o sırada sitede okunan
/// şey de telefonda çalmaz. Log'a kişi ve adres yazılmaz.
/// </summary>
internal sealed partial class PhoneSignalService(
    PhoneSignalQueue queue, IPushTransport transport, IServiceScopeFactory scopes, ILogger<PhoneSignalService> logger) : BackgroundService
{
    public static readonly TimeSpan Gathering = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken))
            {
                await Task.Delay(Gathering, stoppingToken);
                await SendWaitingAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Uygulama kapanıyor.
        }
    }

    internal async Task SendWaitingAsync(CancellationToken cancellationToken)
    {
        var people = new HashSet<Guid>();
        while (queue.Reader.TryRead(out var id))
        {
            people.Add(id);
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var phones = scope.ServiceProvider.GetRequiredService<IPhoneDevices>();
            var addresses = await phones.ListAddressesAsync(people, cancellationToken);
            var gone = new System.Collections.Concurrent.ConcurrentBag<string>();
            var failed = 0;
            await Parallel.ForEachAsync(
                addresses, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = cancellationToken }, async (address, ct) =>
                {
                    switch (await SendOneAsync(address, ct))
                    {
                        case PushOutcome.Gone: gone.Add(address); break;
                        case PushOutcome.Failed: Interlocked.Increment(ref failed); break;
                    }
                });
            foreach (var address in gone)
            {
                await phones.RemoveAddressAsync(address, cancellationToken);
            }

            if (failed > 0)
            {
                LogFailed(failed, addresses.Count);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogRoundFailed(exception);
        }
    }

    private async Task<PushOutcome> SendOneAsync(string address, CancellationToken cancellationToken)
    {
        try
        {
            return await transport.SignalAsync(address, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogSendFailed(exception.GetType().Name);
            return PushOutcome.Failed;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Failed} of {Total} phone signals could not be sent; the notifications stay in the app.")]
    private partial void LogFailed(int failed, int total);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A phone signal failed ({ErrorType}).")]
    private partial void LogSendFailed(string errorType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A round of phone signals failed.")]
    private partial void LogRoundFailed(Exception exception);
}
