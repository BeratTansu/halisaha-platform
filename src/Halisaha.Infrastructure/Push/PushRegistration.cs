using Halisaha.Application.Abstractions.Phones;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Push;

public static class PushRegistration
{
    /// <summary>Telefon bildirimi (Firebase). Ayar boşsa özellik kapalı; doluysa ve okunamıyorsa uygulama açılmaz.</summary>
    public static IServiceCollection AddPhoneAlerts(this IServiceCollection services, Action<PushOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<PushOptions>()
            .Configure(configure)
            .Validate(
                o => o.IsEmpty || FirebaseAccount.TryParse(o.ServiceAccount) is not null,
                $"{PushOptions.SectionName}:ServiceAccount must be the Base64 text of the Firebase service account JSON file.")
            .ValidateOnStart();
        services.AddHttpClient(FirebaseTransport.ClientName, http => http.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<IPushTransport, FirebaseTransport>();
        services.AddSingleton<PhoneSignalQueue>();
        services.AddSingleton<IPhoneSignals>(sp => sp.GetRequiredService<PhoneSignalQueue>());
        services.AddHostedService<PhoneSignalService>();
        return services;
    }
}
