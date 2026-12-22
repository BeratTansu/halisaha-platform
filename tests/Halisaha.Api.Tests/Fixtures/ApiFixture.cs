using Halisaha.Application.Authorization;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Gerçek uygulama (Program.cs'in bütün kayıtları ve pipeline'ı) + gerçek PostgreSQL 17. Ortam "Testing":
/// appsettings.Development.json (yerel 5434 bağlantısı) yüklenmez; connection string yalnızca buradan gelir.
/// Uygulama başlarken migration çalıştırmaz (bilinçli karar); şemayı ve il/ilçe seed'ini fixture kurar.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    /// <summary>Seed'den gelen gerçek bir ilçe. Testler kendi ilçesini oluşturmaz; API'nin gördüğü veri budur.</summary>
    public int SeededDistrictId { get; private set; }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        Factory = CreateFactory();

        using var scope = Factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<HalisahaDbContext>();
        await context.Database.MigrateAsync(); // UseHalisahaSeeding: il/ilçe verisi de yüklenir
        SeededDistrictId = await context.Districts.OrderBy(d => d.Id).Select(d => d.Id).FirstAsync();
    }

    /// <summary>Uygulamanın bir parçasını değiştiren testler için (ör. 500 üretmek): aynı veritabanı, ayrı host.</summary>
    public WebApplicationFactory<Program> CreateFactory(Action<IWebHostBuilder>? configure = null) =>
        TestApp.Create(_container.GetConnectionString(), configure);

    /// <summary>
    /// Aynı PostgreSQL sunucusunda yeni, migrate edilmiş (il/ilçe seed'li) bir veritabanına bağlı host. "Hiç admin
    /// yokken" gibi veritabanının bütününe dair durumlar paylaşılan veritabanında test edilemez: başka testler
    /// orada admin oluşturuyor. Host'u çağıran dispose eder; veritabanı container'la birlikte silinir.
    /// </summary>
    public async Task<WebApplicationFactory<Program>> CreateFactoryWithEmptyDatabaseAsync(Action<IWebHostBuilder>? configure = null)
    {
        var factory = await CreateFactoryWithoutSchemaAsync(configure);
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<HalisahaDbContext>().Database.MigrateAsync();
        return factory;
    }

    /// <summary>Yeni kurulmuş sunucudaki gibi: veritabanı var, içinde tek tablo yok (Dilim 28, <c>migrate</c> komutu).</summary>
    public async Task<WebApplicationFactory<Program>> CreateFactoryWithoutSchemaAsync(Action<IWebHostBuilder>? configure = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(_container.GetConnectionString());
        var databaseName = $"isolated_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", connection);
            await command.ExecuteNonQueryAsync();
        }

        builder.Database = databaseName;
        return TestApp.Create(builder.ConnectionString, configure);
    }

    public async Task<T> QueryAsync<T>(Func<HalisahaDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<HalisahaDbContext>());
    }

    /// <summary>
    /// Kayıtlı bir kullanıcıyı Admin yapar (rol yoksa önce oluşturur), Identity'nin kendi servisleriyle. İlk admin
    /// komutu gelene kadar testlerin admin'e ulaşma yolu; aynı collection'daki testler sırayla koşar, yarış yok.
    /// </summary>
    public async Task MakeAdminAsync(Guid userId)
    {
        using var scope = Factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roles.RoleExistsAsync(Roles.Admin))
        {
            Assert.True((await roles.CreateAsync(new IdentityRole<Guid>(Roles.Admin))).Succeeded);
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new InvalidOperationException("User not found.");
        Assert.True((await users.AddToRoleAsync(user, Roles.Admin)).Succeeded);
    }

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _container.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "Api";
}
