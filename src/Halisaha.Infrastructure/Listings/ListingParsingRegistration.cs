using Halisaha.Application.Abstractions.Listings;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Infrastructure.Listings;

public static class ListingParsingRegistration
{
    /// <summary>
    /// İlan çözümleme (Dilim 19). Ayarların nereden geldiğini çağıran bilir (Api: <c>Ai</c> bölümü). Tavan uygulama açılırken
    /// doğrulanır.
    /// </summary>
    public static IServiceCollection AddListingParsing(this IServiceCollection services, Action<ListingParsingOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<ListingParsingOptions>()
            .Configure(configure)
            .Validate(o => o.DailyLimit >= 0, $"{ListingParsingOptions.SectionName}:DailyLimit must not be negative.")
            .ValidateOnStart();

        services.AddSingleton<IListingParseBudget, DailyListingParseBudget>();
        services.AddScoped<IListingParser, UnavailableListingParser>();
        return services;
    }
}
