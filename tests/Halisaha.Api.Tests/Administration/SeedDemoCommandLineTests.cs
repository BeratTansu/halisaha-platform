using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Administration;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Api.Tests.Administration;

/// <summary>
/// <c>seed-demo</c> (Dilim 28) uygulamanın gerçek DI'ı ve boş, migrate edilmiş bir veritabanıyla. Asıl kanıt uçtan uca: yazılan girişle
/// oturum açılır ve "Takımları dengele" çalışır.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SeedDemoCommandLineTests(ApiFixture fixture)
{
    private readonly StringWriter _output = new();

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    public async Task OutsideDevelopment_Returns2_AndTouchesNothing(string environment)
    {
        // Hiç bağlanılamayan bir adres: komut veritabanına gitseydi 2 dönmez, bağlantı hatası verirdi.
        await using var factory = TestApp.Create(TestApp.UnusedConnectionString);

        Assert.Equal(SeedDemoCommandLine.NotDevelopment, await RunAsync(factory, environment));

        Assert.Contains(environment, _output.ToString());
        Assert.DoesNotContain(SeedDemoCommandLine.Password, _output.ToString());
    }

    [Fact]
    public async Task InDevelopment_AFullMixedMatchIsReady_AndTheOrganizerCanBalanceIt()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();

        Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));

        var match = await QueryAsync(factory, c => c.Matches.Include(m => m.Participations).Include(m => m.Guests).SingleAsync());
        Assert.Equal((MatchType.Mixed, 14, 14, 0), (match.Type, match.Capacity, match.Participations.Count, match.Guests.Count));

        var client = factory.CreateClient();
        var token = await LoginAsync(client);
        Assert.Contains($"/matches/{match.Id}/manage", _output.ToString());

        var response = await PostAsync(client, $"/api/matches/{match.Id}/lineup/balance-preview", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var preview = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((1, 1), (preview.RootElement.GetProperty("goalkeepersA").GetInt32(), preview.RootElement.GetProperty("goalkeepersB").GetInt32()));
        Assert.True(preview.RootElement.GetProperty("moved").GetInt32() > 0, "The match must start unbalanced, or there is nothing to show.");
    }

    [Fact]
    public async Task TheMembers_DifferInLevelLineAndAttributes_AndAnsweredTheProfileQuestions()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        await RunAsync(factory);

        var profiles = await QueryAsync(factory, c => c.PlayerProfiles.AsNoTracking().ToListAsync());

        Assert.Equal(14, profiles.Count);
        Assert.All(profiles, p => Assert.False(p.IsAssessmentPending));
        Assert.Equal([2, 3, 4, 5], profiles.Select(p => p.SkillLevel).Distinct().Order());
        Assert.Equal(
            [(Position.Goalkeeper, 2), (Position.Defender, 4), (Position.Midfielder, 4), (Position.Forward, 4)],
            profiles.GroupBy(p => p.PreferredPosition).Select(g => (g.Key, g.Count())).OrderBy(x => x.Key));
        // Aynı seviyedekiler bile aynı oyuncu değil: özellik dengesi ölçütünün işi olsun.
        Assert.Equal(14, profiles.Select(p => string.Join(',', p.AssessmentAnswers.OrderBy(a => a.Question).Select(a => a.Answer)) + p.PreferredPosition).Distinct().Count());
    }

    [Fact]
    public async Task ASecondRun_ReusesTheAccountsAndTheVenue_AndOpensANewMatch()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));

        Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));

        Assert.Equal((14, 1, 2), (
            await QueryAsync(factory, c => c.PlayerProfiles.CountAsync()),
            await QueryAsync(factory, c => c.Venues.CountAsync()),
            await QueryAsync(factory, c => c.Matches.CountAsync(m => m.Participations.Count() == 14))));
    }

    [Fact]
    public async Task AnAccountWithAnotherPassword_Returns1_AndSaysWhy()
    {
        await using var factory = await fixture.CreateFactoryWithEmptyDatabaseAsync();
        var districtId = await QueryAsync(factory, c => c.Districts.OrderBy(d => d.Id).Select(d => d.Id).FirstAsync());
        var registered = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new
        {
            email = SeedDemoCommandLine.Players[0].Email,
            password = "baska-parola-1",
            firstName = "Ahmet",
            lastName = "Yılmaz",
            preferredPosition = "Forward",
            preferredDistrictId = districtId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);

        Assert.Equal(SeedDemoCommandLine.Failed, await RunAsync(factory));

        Assert.Contains("auth.email_taken", _output.ToString());
        Assert.Equal(0, await QueryAsync(factory, c => c.Matches.CountAsync()));
    }

    private Task<int> RunAsync(WebApplicationFactory<Program> factory, string environment = "Development") =>
        SeedDemoCommandLine.RunAsync(factory.Services, new Env(environment), _output);

    private static async Task<T> QueryAsync<T>(WebApplicationFactory<Program> factory, Func<HalisahaDbContext, Task<T>> query)
    {
        using var scope = factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<HalisahaDbContext>());
    }

    private static async Task<string> LoginAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login", new { email = SeedDemoCommandLine.Players[0].Email, password = SeedDemoCommandLine.Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new { }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Halisaha.Api";
        public string ContentRootPath { get; set; } = "/";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
