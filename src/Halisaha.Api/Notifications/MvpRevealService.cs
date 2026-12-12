using Halisaha.Application.Commands.Mvp;

namespace Halisaha.Api.Notifications;

/// <summary>
/// 48 saati dolan maçların MVP sonucunu açıklayan arka plan işi (Dilim 22, N22-8): açılışta bir kez, sonra 10 dakikada bir.
/// Herkes oy verdiyse sonuç zaten oy anında açıklanır; bu iş yalnızca \"en geç 48 saatte\"yi tutar. Gecikme en çok bir tur.
/// Hata uygulamayı durdurmaz (handler her maçı ayrı dener ve loglar). <c>Mvp:Reveal:Enabled=false</c> kapatır (testler kendi
/// saatleriyle paylaşılan veritabanında açıklama yapmasın diye; handler testte doğrudan çağrılır).
/// </summary>
public sealed class MvpRevealService(IServiceScopeFactory scopes, ILogger<MvpRevealService> logger) : BackgroundService
{
    public const string EnabledSetting = "Mvp:Reveal:Enabled";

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
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var revealed = await scope.ServiceProvider.GetRequiredService<RevealDueMvpsHandler>().HandleAsync(cancellationToken);
            if (revealed > 0)
            {
                logger.LogInformation("Revealed the MVP of {Count} matches.", revealed);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Revealing MVPs failed; it will be retried on the next run.");
        }
    }
}
