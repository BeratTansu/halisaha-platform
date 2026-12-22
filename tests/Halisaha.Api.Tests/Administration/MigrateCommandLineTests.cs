using System.Net;
using System.Text.Json;
using Halisaha.Api.Administration;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Api.Tests.Administration;

/// <summary>
/// <c>migrate</c> (Dilim 28) içinde tek tablo olmayan bir veritabanında, uygulamanın gerçek DI'ıyla. Kanıt dışarıdan: komuttan önce
/// sağlıksız olan uygulama sonra il listesini verir.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class MigrateCommandLineTests(ApiFixture fixture)
{
    private readonly ListLoggerProvider _logs = new();

    private Task<int> RunAsync(WebApplicationFactory<Program> factory) =>
        MigrateCommandLine.RunAsync(factory.Services, _logs.CreateLogger("migrate"));

    [Fact]
    public async Task OnAnEmptyDatabase_BringsTheSchema_AndTheProvinceList()
    {
        await using var factory = await fixture.CreateFactoryWithoutSchemaAsync();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health")).StatusCode);

        var exitCode = await RunAsync(factory);

        Assert.Equal(MigrateCommandLine.Success, exitCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        using var provinces = JsonDocument.Parse(await client.GetStringAsync("/api/locations/provinces"));
        Assert.Equal(81, provinces.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task RunningItAgain_AppliesNothing_ButRepairsTheProvinceList()
    {
        await using var factory = await fixture.CreateFactoryWithoutSchemaAsync();
        Assert.Equal(MigrateCommandLine.Success, await RunAsync(factory));
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<HalisahaDbContext>().Provinces
                .Where(p => p.Id == 15).ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, "Yanlış"));
        }

        Assert.Equal(MigrateCommandLine.Success, await RunAsync(factory));

        Assert.EndsWith("0 migration(s) applied, 81 provinces.", _logs.Entries.Last().Message, StringComparison.Ordinal);
        using var client = factory.CreateClient();
        Assert.Contains("Burdur", await client.GetStringAsync("/api/locations/provinces"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenTheDatabaseIsDown_Returns1_AndTheLogHasNoPassword()
    {
        await using var factory = TestApp.Create("Host=127.0.0.1;Port=1;Database=halisaha;Username=sahip;Password=cok-gizli-parola");

        var exitCode = await RunAsync(factory);

        Assert.Equal(MigrateCommandLine.Failed, exitCode); // deploy betiği yeni sürümü başlatmaz
        var error = Assert.Single(_logs.Entries, e => e.Level == LogLevel.Error);
        Assert.DoesNotContain("cok-gizli-parola", error.Message + error.Exception, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenAMigrationFails_Returns1() // ör. aynı adlı bir tablo elle açılmış
    {
        await using var factory = await fixture.CreateFactoryWithoutSchemaAsync();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<HalisahaDbContext>().Database
                .ExecuteSqlRawAsync("CREATE TABLE \"Provinces\" (x int)");
        }

        Assert.Equal(MigrateCommandLine.Failed, await RunAsync(factory));
    }
}
