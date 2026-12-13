using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Administration;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Application.Authorization;
using Halisaha.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Api.Tests.Administration;

/// <summary>
/// İlk admin komutu (Dilim 6, karar B) uygulamanın gerçek DI'ı ve gerçek PostgreSQL ile. "Hiç admin yok" durumu
/// paylaşılan veritabanında kurulamadığı için her test kendi boş veritabanını kullanır. Komutun asıl kanıtı
/// uçtan uca: oluşturulan admin gerçek login endpoint'inden token alır ve admin endpoint'ine girer.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class CreateAdminCommandLineTests(ApiFixture fixture)
{
    private const string Password = "halisaha1";

    private readonly ListLoggerProvider _logs = new();

    [Fact]
    public async Task MissingSettings_Returns2_WithoutTouchingTheDatabase()
    {
        // Paylaşılan host yeter: ayar yoksa komut veritabanına hiç gitmez.
        var exitCode = await RunAsync(fixture.Factory, email: null, password: null);

        Assert.Equal(CreateAdminCommandLine.MissingSettings, exitCode);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(CreateAdminCommandLine.PasswordKey));
    }

    [Fact]
    public async Task FirstRun_CreatesAnAdminWithoutProfile_WhoSignsInAsAdmin()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync(AuthTestController.AddTo);
        var email = UniqueEmail();

        var exitCode = await RunAsync(factory, email, Password);

        Assert.Equal(CreateAdminCommandLine.Success, exitCode);
        var client = factory.CreateClient();
        var token = await LoginAsync(client, email);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, $"/{AuthTestController.BasePath}/admin", token)).StatusCode);

        using var me = JsonDocument.Parse(await (await SendAsync(client, "/api/me", token)).Content.ReadAsStringAsync());
        Assert.True(me.RootElement.GetProperty("isAdmin").GetBoolean());
        Assert.Equal(JsonValueKind.Null, me.RootElement.GetProperty("profile").ValueKind); // admin oyuncu değil
    }

    [Fact]
    public async Task SecondRun_ChangesNothing_EvenWithAnotherEmail()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        Assert.Equal(CreateAdminCommandLine.Success, await RunAsync(factory, UniqueEmail(), Password));

        var exitCode = await RunAsync(factory, UniqueEmail(), Password);

        Assert.Equal(CreateAdminCommandLine.Success, exitCode);
        Assert.Single(await AdminsAsync(factory));
        Assert.Contains(_logs.Entries, e => e.Message == "An admin already exists; nothing was changed.");
    }

    [Fact]
    public async Task EmailOfAPlayer_Returns1_AndLeavesNoHalfWrittenRole()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        var email = UniqueEmail();
        await RegisterPlayerAsync(factory, email);

        var exitCode = await RunAsync(factory, email, Password);

        // Oyuncu admin yapılmaz. Rol, kullanıcıdan önce aynı transaction'da oluşturuldu: rollback onu da sildi.
        Assert.Equal(CreateAdminCommandLine.Failed, exitCode);
        using var scope = factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>().RoleExistsAsync(Roles.Admin));
    }

    [Fact]
    public async Task PasswordAgainstThePolicy_Returns1_AndCreatesNoAdmin()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();

        var exitCode = await RunAsync(factory, UniqueEmail(), "kisa");

        Assert.Equal(CreateAdminCommandLine.Failed, exitCode);
        Assert.Empty(await AdminsAsync(factory));
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && e.Message.StartsWith("Password:"));
    }

    [Fact]
    public async Task Logs_NeverContainTheEmailOrThePassword()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        var email = UniqueEmail();

        await RunAsync(factory, email, "kisa");      // hata yolu
        await RunAsync(factory, email, Password);    // başarı yolu

        Assert.NotEmpty(_logs.Entries);
        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains(email) || e.State.Contains(email));
        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains(Password) || e.State.Contains(Password));
    }

    // ---- yardımcılar ----

    private Task<int> RunAsync(WebApplicationFactory<Program> factory, string? email, string? password)
    {
        var settings = new Dictionary<string, string?>();
        if (email is not null) settings[CreateAdminCommandLine.EmailKey] = email;
        if (password is not null) settings[CreateAdminCommandLine.PasswordKey] = password;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

        return CreateAdminCommandLine.RunAsync(factory.Services, configuration, _logs.CreateLogger("create-admin"));
    }

    private static async Task<IList<ApplicationUser>> AdminsAsync(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().GetUsersInRoleAsync(Roles.Admin);
    }

    private static async Task RegisterPlayerAsync(WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var districtId = scope.ServiceProvider.GetRequiredService<Halisaha.Infrastructure.Persistence.HalisahaDbContext>()
            .Districts.OrderBy(d => d.Id).Select(d => d.Id).First();
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = Password,
            firstName = "Mert",
            lastName = "Kaya",
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = districtId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<string> LoginAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static string UniqueEmail() => $"{Guid.NewGuid():N}@test.local";
}
