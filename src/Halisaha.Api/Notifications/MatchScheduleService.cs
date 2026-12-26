using Halisaha.Application.Commands.Matches;

namespace Halisaha.Api.Notifications;

/// <summary>
/// Saati gelen işler (Dilim 35): haftalık maçın yenisini açar ve yaklaşan maçları hatırlatır; takım maçında kadroyu seçmeyi de (Karar 42). Açılışta bir kez, sonra 10 dakikada bir;
/// gecikme en çok bir tur. Her biri ayrı dener: birinin hatası ötekini durdurmaz, uygulamayı da. <c>Matches:Schedule:Enabled=false</c>
/// kapatır (testler kendi saatleriyle paylaşılan veritabanında maç açmasın diye; handler'lar testte doğrudan çağrılır).
/// </summary>
public sealed class MatchScheduleService(IServiceScopeFactory scopes, ILogger<MatchScheduleService> logger) : BackgroundService
{
    public const string EnabledSetting = "Matches:Schedule:Enabled";

    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await TryAsync<OpenWeeklyMatchesHandler>(h => h.HandleAsync(cancellationToken), "Opened {Count} weekly matches.");
        await TryAsync<Halisaha.Application.Commands.Squads.SendRosterRemindersHandler>(
            h => h.HandleAsync(cancellationToken), "Reminded the managers of {Count} team matches to choose the roster.");
        await TryAsync<Halisaha.Application.Commands.Opponents.SendBookingRemindersHandler>(
            h => h.HandleAsync(cancellationToken), "Reminded the managers of {Count} matches to book the venue.");
        await TryAsync<Halisaha.Application.Commands.Opponents.AcceptSilentScoresHandler>(
            h => h.HandleAsync(cancellationToken), "Accepted {Count} scores nobody objected to.");
        await TryAsync<SendMatchRemindersHandler>(h => h.HandleAsync(cancellationToken), "Sent reminders for {Count} matches.");
    }

    private async Task TryAsync<THandler>(Func<THandler, Task<int>> run, string message)
        where THandler : notnull
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var count = await run(scope.ServiceProvider.GetRequiredService<THandler>());
            if (count > 0)
            {
#pragma warning disable CA2254 // sabit metinler, yukarıda
                logger.LogInformation(message, count);
#pragma warning restore CA2254
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "{Handler} failed; it will be retried on the next run.", typeof(THandler).Name);
        }
    }
}
