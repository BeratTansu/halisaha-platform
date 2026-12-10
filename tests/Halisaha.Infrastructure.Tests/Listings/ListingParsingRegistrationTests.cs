using Halisaha.Application.Abstractions.Listings;
using Halisaha.Infrastructure.Listings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Halisaha.Infrastructure.Tests.Listings;

/// <summary>Karar 19-2: anahtar yoksa özellik kapalı ama uygulama açılır; Fake yalnızca Development'ta.</summary>
public class ListingParsingRegistrationTests
{
    [Fact]
    public void WithoutAKey_TheParserIsUnavailable()
    {
        using var provider = Build(_ => { });

        Assert.IsType<UnavailableListingParser>(Resolve(provider));
    }

    [Fact]
    public void WithAKey_TheParserIsGroq_AtTheConfiguredAddress()
    {
        using var provider = Build(o => (o.ApiKey, o.BaseUrl) = ("key", "https://example.test/v1/"));

        Assert.IsType<GroqListingParser>(Resolve(provider));
    }

    [Fact]
    public void Fake_IsUsedOnlyWhenAllowed()
    {
        using (var allowed = Build(o => o.Provider = ListingParsingOptions.FakeProvider, allowFake: true))
        {
            Assert.IsType<FakeListingParser>(Resolve(allowed));
        }

        using var refused = Build(o => o.Provider = ListingParsingOptions.FakeProvider);
        var exception = Assert.Throws<OptionsValidationException>(() => refused.GetRequiredService<IOptions<ListingParsingOptions>>().Value);
        Assert.Contains("Fake is allowed only in Development", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://api.groq.com/openai/v1/")]
    [InlineData("not a url")]
    public void APlainHttpOrBrokenAddress_IsRefused(string baseUrl)
    {
        using var provider = Build(o => o.BaseUrl = baseUrl);

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<ListingParsingOptions>>().Value);
    }

    private static ServiceProvider Build(Action<ListingParsingOptions> configure, bool allowFake = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddListingParsing(configure, allowFake);
        return services.BuildServiceProvider();
    }

    private static IListingParser Resolve(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IListingParser>();
    }
}
