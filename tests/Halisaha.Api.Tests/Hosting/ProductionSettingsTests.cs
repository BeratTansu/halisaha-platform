using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Halisaha.Api.Tests.Hosting;

/// <summary>
/// Production'ın açılış şartları (Dilim 28): eksik ya da tehlikeli ayarla uygulama açılmaz. Veritabanı gerekmez.
/// </summary>
public sealed class ProductionSettingsTests : IDisposable
{
    private readonly string _keys = Path.Combine(Path.GetTempPath(), $"halisaha-keys-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_keys))
        {
            Directory.Delete(_keys, recursive: true);
        }
    }

    private WebApplicationFactory<Program> Production(string? key = null, string value = "") =>
        TestApp.Create(TestApp.UnusedConnectionString, builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ReverseProxy:KnownNetworks:0", "172.30.0.0/24");
            builder.UseSetting("DataProtection:KeysPath", _keys);
            if (key is not null)
            {
                builder.UseSetting(key, value);
            }
        });

    [Fact]
    public void WithEverySetting_TheAppStarts_AndCreatesTheKeyFolder()
    {
        using var factory = Production();
        using var client = factory.CreateClient();

        Assert.True(Directory.Exists(_keys));
        Assert.DoesNotContain(Directory.EnumerateFiles(_keys), f => Path.GetFileName(f).StartsWith(".write-test", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("DataProtection:KeysPath", "", "DataProtection:KeysPath is required in Production")]
    [InlineData("DataProtection:KeysPath", "keys", "must be a full path")] // göreli yol konteynerin içinde kalırdı
    [InlineData("ReverseProxy:KnownNetworks:0", "0.0.0.0/0", "/8 or narrower")] // herkese güven
    [InlineData("ReverseProxy:KnownNetworks:0", "::/0", "/8 or narrower")]
    [InlineData("ReverseProxy:KnownNetworks:0", "caddy", "in CIDR form")]
    [InlineData("Email:PublicBaseUrl", "http://halisaha.test", "PublicBaseUrl must be https")]
    public void AMissingOrDangerousSetting_StopsTheApp(string key, string value, string expected)
    {
        using var factory = Production(key, value);

        Assert.Contains(expected, Refusal(factory), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryMissingSetting_IsNamedAtOnce() // sunucuda dört kez açıp kapatarak öğrenilmesin
    {
        using var factory = TestApp.Create(TestApp.UnusedConnectionString, builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Jwt:SigningKey", "");
            builder.UseSetting("Email:Smtp:Host", "");
        });

        var refusal = Refusal(factory);

        Assert.Contains("ReverseProxy:KnownNetworks is required in Production", refusal, StringComparison.Ordinal);
        Assert.Contains("DataProtection:KeysPath is required in Production", refusal, StringComparison.Ordinal);
        Assert.Contains("Jwt:SigningKey is not configured", refusal, StringComparison.Ordinal);
        Assert.Contains("Email:Smtp:Host is required", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyFolderThatCannotBeWritten_StopsTheApp()
    {
        // Klasörün üstü bir dosya: yazma izni olmayan volume gibi, klasör oluşturulamaz.
        var file = Path.GetTempFileName();
        try
        {
            using var factory = Production("DataProtection:KeysPath", Path.Combine(file, "keys"));

            Assert.Contains("the application can write to", Refusal(factory), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void SqlCommands_AreNotLogged() // yoğun akşamda her istek onlarca satır yazardı
    {
        using var factory = Production();

        var logger = factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

        Assert.False(logger.IsEnabled(LogLevel.Information));
        Assert.True(logger.IsEnabled(LogLevel.Warning)); // hata veren komut görünür
    }

    private static string Refusal(WebApplicationFactory<Program> factory) =>
        string.Join(" ", Flatten(Assert.ThrowsAny<Exception>(() => factory.CreateClient()))
            .Select(e => e is OptionsValidationException v ? string.Join(" ", v.Failures) : e.Message));

    private static IEnumerable<Exception> Flatten(Exception? exception) => exception switch
    {
        null => [],
        AggregateException aggregate => aggregate.InnerExceptions.SelectMany(Flatten).Prepend(aggregate),
        _ => Flatten(exception.InnerException).Prepend(exception),
    };
}
