using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Administration;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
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
        await using var factory = await CreateFactoryAsync();

        Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));

        var match = await QueryAsync(factory, c => c.Matches.Include(m => m.Participations).Include(m => m.Guests)
            .SingleAsync(m => m.Description == "Demo maçı"));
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
        await using var factory = await CreateFactoryAsync();
        await RunAsync(factory);

        var roster = await QueryAsync(factory, c => c.Matches.Where(m => m.Description == "Demo maçı")
            .SelectMany(m => m.Participations).Select(p => p.PlayerId).ToListAsync());
        var profiles = await QueryAsync(factory, c => c.PlayerProfiles.AsNoTracking().Where(p => roster.Contains(p.UserId)).ToListAsync());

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
        await using var factory = await CreateFactoryAsync();
        Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));

        Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));

        // Açık yedi maç: beşi eksik oyuncu arıyor, ikisi haftalık maçların yenisi (Dilim 35).
        Assert.Equal((18, 3, 2, 6, 7), (
            await QueryAsync(factory, c => c.PlayerProfiles.CountAsync()),
            await QueryAsync(factory, c => c.Venues.CountAsync()),
            await QueryAsync(factory, c => c.Matches.CountAsync(m => m.Description == "Demo maçı")),
            await QueryAsync(factory, c => c.Matches.CountAsync(m => m.Status == MatchStatus.Completed)),
            await QueryAsync(factory, c => c.Matches.CountAsync(m => m.Status == MatchStatus.Open && m.Description != "Demo maçı"))));
    }

    [Fact]
    public async Task TheHistory_HasScoresGoalsRatingsAndWinners_AndYesterdayWaitsForApproval()
    {
        await using var factory = await CreateFactoryAsync();
        await RunAsync(factory);

        var played = await QueryAsync(factory, c => c.Matches.AsNoTracking().Include(m => m.Participations).Include(m => m.Guests).Include(m => m.Mvps)
            .Where(m => m.Status == MatchStatus.Completed).OrderBy(m => m.StartsAt).ToListAsync());
        Assert.Equal(6, played.Count);
        Assert.All(played, m => Assert.NotNull(m.Score));
        Assert.All(played, m => Assert.True(m.StartsAt < DateTimeOffset.UtcNow));

        var finished = played[..^1];
        Assert.All(finished, m => Assert.All(m.Participations, p => Assert.False(p.IsAwaitingApproval)));
        Assert.All(finished, m => Assert.NotEmpty(m.Mvps));
        Assert.All(finished, m => Assert.Contains(m.Participations, p => p.Approved is { Goals: > 0 }));
        Assert.All(played[^1].Participations, p => Assert.True(p.IsAwaitingApproval));

        // Dünkü maçta "Hepsi doğru" gerçekten geçer: yazılan goller skoru aşmıyor.
        var client = factory.CreateClient();
        var token = await LoginAsync(client);
        var last = played[^1];
        var body = new
        {
            players = last.Participations.Select(p => new
            {
                playerId = p.PlayerId, declaredGoals = p.DeclaredGoals, declaredAssists = p.DeclaredAssists, goals = p.DeclaredGoals, assists = p.DeclaredAssists,
            }),
        };
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/matches/{last.Id}/stats/approvals") { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(request)).StatusCode);
    }

    /// <summary>Provada görülen, sunumda da çıkar: golcüler ve maçın oyuncuları rastgele Id'lere bağlı değil.</summary>
    [Fact]
    public async Task EveryNewDatabase_TellsTheSameStory()
    {
        var stories = new List<string[]>();
        for (var i = 0; i < 2; i++)
        {
            await using var factory = await CreateFactoryAsync();
            Assert.Equal(SeedDemoCommandLine.Success, await RunAsync(factory));
            stories.Add(await QueryAsync(factory, async c =>
            {
                var names = await c.Users.ToDictionaryAsync(u => u.Id, u => u.FirstName);
                var played = await c.Matches.AsNoTracking().Include(m => m.Participations).Include(m => m.Mvps)
                    .Where(m => m.Status == MatchStatus.Completed).OrderBy(m => m.StartsAt).ToListAsync();
                return played.SelectMany((m, n) => m.Participations.Select(p => $"{n} {names[p.PlayerId]} {p.DeclaredGoals}-{p.DeclaredAssists}")
                    .Concat(m.Mvps.Select(v => $"{n} MVP {(v.PlayerId is { } id ? names[id] : "+1")}"))
                    .Order(StringComparer.Ordinal)).ToArray();
            }));
        }

        Assert.Equal(stories[0], stories[1]);
    }

    [Fact]
    public async Task ThereAreFriendsApplicationsAnInvitationAndAvailablePlayers()
    {
        await using var factory = await CreateFactoryAsync();
        await RunAsync(factory);

        var ahmet = await QueryAsync(factory, c => c.Users.Where(u => u.Email == SeedDemoCommandLine.Players[0].Email).Select(u => u.Id).SingleAsync());
        // İki davet: Kerem'in davet ettiği maç ve haftalık maçının sorusu.
        Assert.Equal((6, 1, 2, 2, 3), (
            await QueryAsync(factory, c => c.Friendships.CountAsync(f => f.UserAId == ahmet || f.UserBId == ahmet)),
            await QueryAsync(factory, c => c.FriendRequests.CountAsync(r => r.RecipientId == ahmet && r.Status == FriendRequestStatus.Pending)),
            await QueryAsync(factory, c => c.MatchRequests.CountAsync(r => r.Type == RequestType.Application && r.Status == RequestStatus.Pending)),
            await QueryAsync(factory, c => c.MatchRequests.CountAsync(r => r.Type == RequestType.Invitation && r.Status == RequestStatus.Pending && r.PlayerId == ahmet)),
            await QueryAsync(factory, c => c.PlayerAvailabilities.CountAsync())));

        // Zilde yalnızca cevap bekleyenler: kadroların kurulurkenki başvuruları okunmuş.
        Assert.Equal(
            [NotificationType.ApplicationReceived, NotificationType.ApplicationReceived, NotificationType.InvitationReceived,
                NotificationType.FriendRequestReceived, NotificationType.StatsAwaitingApproval,
                NotificationType.WeeklyCall, NotificationType.WeeklyOpened, NotificationType.WeeklyDeclined],
            await QueryAsync(factory, c => c.Notifications.Where(n => n.RecipientUserId == ahmet && n.ReadAt == null).Select(n => n.Type).OrderBy(t => t).ToListAsync()));
    }

    /// <summary>
    /// Dilim 35: Ahmet'in haftalık maçında beş kişi "varım" demiş, biri gelemiyor, altısının cevabı bekleniyor; Kerem'inkinde herkes yeni soruldu.
    /// </summary>
    [Fact]
    public async Task TheWeeklyMatches_AreHalfAnswered()
    {
        await using var factory = await CreateFactoryAsync();
        await RunAsync(factory);

        var weekly = await QueryAsync(factory, c => c.Matches.Where(m => m.PreviousMatchId != null).OrderBy(m => m.StartsAt)
            .Select(m => new
            {
                Roster = m.Participations.Count(),
                Waiting = c.MatchRequests.Count(r => r.MatchId == m.Id && r.Source == RequestSource.Weekly && r.Status == RequestStatus.Pending),
            })
            .ToListAsync());

        Assert.Equal([(6, 6), (1, 13)], weekly.Select(w => (w.Roster, w.Waiting)));
    }

    /// <summary>Dilim 34: Ara ekranı gün çipleri, ücretler ve komşu ilçedeki maçla açılır.</summary>
    [Fact]
    public async Task TheSearchPage_HasDaysPricesAndANeighbouringDistrict()
    {
        await using var factory = await CreateFactoryAsync();
        await RunAsync(factory);

        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/matches/search") { Content = JsonContent.Create(new { }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(client));
        using var json = JsonDocument.Parse(await (await client.SendAsync(request)).Content.ReadAsStringAsync());

        Assert.Equal(4, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Contains(json.RootElement.GetProperty("items").EnumerateArray(), i => i.GetProperty("pricePerPlayer").ValueKind == JsonValueKind.Number);
        Assert.True(json.RootElement.GetProperty("days").GetArrayLength() >= 3);
        var neighbours = json.RootElement.GetProperty("nearby").GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, neighbours.Count);
        Assert.All(neighbours, n => Assert.Equal(SeedDemoCommandLine.NeighbourVenueName, n.GetProperty("venue").GetProperty("name").GetString()));
    }

    [Fact]
    public async Task ThereAreMessagesToRead()
    {
        await using var factory = await CreateFactoryAsync();
        await RunAsync(factory);

        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/conversations");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(client));
        using var chats = JsonDocument.Parse(await (await client.SendAsync(request)).Content.ReadAsStringAsync());

        Assert.Equal(
            [("Mert K.", 1), ("Kerem A.", 1), (SeedDemoCommandLine.VenueName, 2)],
            chats.RootElement.EnumerateArray().Select(c => (c.GetProperty("title").GetString(), c.GetProperty("unread").GetInt32())));
    }

    [Fact]
    public async Task TheRunningServer_NeverUsesTheDemoClock()
    {
        await using var factory = TestApp.Create(TestApp.UnusedConnectionString);

        Assert.Same(TimeProvider.System, factory.Services.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public async Task AnAccountWithAnotherPassword_Returns1_AndSaysWhy()
    {
        await using var factory = await CreateFactoryAsync();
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

    // Program.cs'in seed-demo komutunda yaptığı: gerçek saat yerine DemoClock.
    private Task<WebApplicationFactory<Program>> CreateFactoryAsync() =>
        fixture.CreateFactoryWithEmptyDatabaseAsync(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<TimeProvider>(new DemoClock())));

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
