using Halisaha.Application.Commands.Notifications;

namespace Halisaha.Api.Notifications;

/// <summary>
/// 30 günden eski bildirimleri (Dilim 26'dan beri saklama süresi dolan arkadaşlık verisini, Dilim 27'den beri süresi dolan
/// müsaitlikleri de) silen arka plan işi (Dilim 21, 21-6 A): uygulama açılınca bir kez, sonra 6 saatte bir.
/// Ayrı bir zamanlayıcı servisi yok: tek sorgu, tek uygulama. Birden çok kopya çalışsa da zararsız (aynı DELETE).
/// Hata uygulamayı durdurmaz: loglanır, bir sonraki turda yeniden denenir. <c>Notifications:Cleanup:Enabled=false</c> kapatır
/// (testler kendi saatleriyle paylaşılan veritabanını temizlemesin diye).
/// </summary>
public sealed class NotificationCleanupService(IServiceScopeFactory scopes, ILogger<NotificationCleanupService> logger) : BackgroundService
{
    public const string EnabledSetting = "Notifications:Cleanup:Enabled";

    public static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Bir tur. Handler scoped (DbContext'e bağlı): her tur kendi scope'unda.</summary>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var deleted = await scope.ServiceProvider.GetRequiredService<CleanUpNotificationsHandler>().HandleAsync(cancellationToken);
            if (deleted > 0)
            {
                logger.LogInformation("Deleted {Count} notifications older than the retention period.", deleted);
            }

            // Dilim 26: arkadaşlık verisinin saklama süreleri (bildirimler 180 gün, biten istek ve bağlantılar) aynı turda.
            var friendData = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Friends.CleanUpFriendDataHandler>()
                .HandleAsync(cancellationToken);
            if (friendData > 0)
            {
                logger.LogInformation("Deleted {Count} friend requests, links and reports past their retention.", friendData);
            }

            // Dilim 27: süresi dolan müsaitlikler (geçmiş tutulmaz). Log'a yalnızca sayı; ilçe ya da kişi yazılmaz.
            var availability = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Availability.CleanUpAvailabilityHandler>()
                .HandleAsync(cancellationToken);
            if (availability > 0)
            {
                logger.LogInformation("Deleted {Count} expired availabilities.", availability);
            }

            // Dilim 32: saklama süresi dolan mesajlar. Log'a yalnızca sayı.
            var messages = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Chat.CleanUpChatHandler>().HandleAsync(cancellationToken);
            if (messages > 0)
            {
                logger.LogInformation("Deleted {Count} chat messages past their retention.", messages);
            }

            // Dilim 36: karar verilmiş saha önerileri ve yönetici işlem kaydı.
            var adminData = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Venues.CleanUpAdminDataHandler>().HandleAsync(cancellationToken);
            if (adminData > 0)
            {
                logger.LogInformation("Deleted {Count} venue suggestions and admin actions past their retention.", adminData);
            }

            // Karar 42: "var mısın?" cevapları (maçtan 30 gün), bitmiş takım davetleri ve bağlantılar, incelenmiş takım bildirimleri.
            var squadData = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Squads.CleanUpSquadDataHandler>()
                .HandleAsync(cancellationToken);
            if (squadData > 0)
            {
                logger.LogInformation("Deleted {Count} team answers, invitations, links and reports past their retention.", squadData);
            }

            // Karar 42, Paket 2: biten rakip ilanları ve teklifler (30 gün), iptalle çözülen bağlar.
            var opponentData = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Commands.Opponents.CleanUpOpponentDataHandler>()
                .HandleAsync(cancellationToken);
            if (opponentData > 0)
            {
                logger.LogInformation("Deleted {Count} opponent ads, offers and dissolved pairings past their retention.", opponentData);
            }

            // Oturumu bitmiş telefonlar: bir daha kullanılmayacak adres saklanmaz.
            var phones = await scope.ServiceProvider.GetRequiredService<Halisaha.Application.Abstractions.Phones.IPhoneDevices>().DeleteEndedAsync(cancellationToken);
            if (phones > 0)
            {
                logger.LogInformation("Deleted {Count} phones whose session has ended.", phones);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Notification cleanup failed; it will be retried on the next run.");
        }
    }
}
