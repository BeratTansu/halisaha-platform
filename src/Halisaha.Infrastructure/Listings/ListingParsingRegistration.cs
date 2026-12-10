using Halisaha.Application.Abstractions.Listings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Listings;

public static class ListingParsingRegistration
{
    /// <summary>
    /// İlan çözümleme (Dilim 19). Ayarların nereden geldiğini çağıran bilir (Api: <c>Ai</c> bölümü). Sağlayıcı istek başına
    /// ayardan seçilir: <c>Fake</c> (yalnızca <paramref name="allowFake"/> doğruysa, yani Development), anahtar varsa Groq,
    /// yoksa her istekte 503. Ayarlar uygulama açılırken doğrulanır.
    /// </summary>
    public static IServiceCollection AddListingParsing(
        this IServiceCollection services, Action<ListingParsingOptions> configure, bool allowFake = false)
    {
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<ListingParsingOptions>()
            .Configure(configure)
            .Validate(o => o.DailyLimit >= 0, $"{ListingParsingOptions.SectionName}:DailyLimit must not be negative.")
            .Validate(o => o.TimeoutSeconds is >= 1 and <= 60, $"{ListingParsingOptions.SectionName}:TimeoutSeconds must be between 1 and 60.")
            .Validate(o => o.MaxOutputTokens is >= 100 and <= 2000, $"{ListingParsingOptions.SectionName}:MaxOutputTokens must be between 100 and 2000.")
            .Validate(
                o => o.Provider is ListingParsingOptions.GroqProvider || (o.Provider is ListingParsingOptions.FakeProvider && allowFake),
                $"{ListingParsingOptions.SectionName}:Provider must be Groq (Fake is allowed only in Development).")
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps,
                $"{ListingParsingOptions.SectionName}:BaseUrl must be an absolute https address.")
            .ValidateOnStart();

        services.AddSingleton<IListingParseBudget, DailyListingParseBudget>();
        services.AddHttpClient<GroqListingParser>((sp, http) =>
        {
            // Zaman aşımını parser kendi token'ıyla uygular (hangisinin vazgeçtiğini ayırmak için); burada üst sınır.
            http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<ListingParsingOptions>>().Value.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(90);
        });
        services.AddScoped<IListingParser>(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<ListingParsingOptions>>().Value;
            if (settings.Provider == ListingParsingOptions.FakeProvider)
            {
                return new FakeListingParser();
            }

            return string.IsNullOrWhiteSpace(settings.ApiKey)
                ? new UnavailableListingParser()
                : sp.GetRequiredService<GroqListingParser>();
        });
        return services;
    }
}
