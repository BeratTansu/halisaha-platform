using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Organizatörün başvuru listesi gerçek PostgreSQL'de: yalnızca bu maçın bekleyen başvuruları (davetler, kapanmışlar
/// ve başka maçlar yok), ilk gelen üstte, oyuncu "Ad S." + pozisyon + seviye, tek SQL ve tam soyadı okunmadan.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchRequestQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task PendingRequests_OnlyThisMatchesOpenApplicationsAndInvitations_FirstComeFirst()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await CreatePlayerAsync("Ahmet", "Yılmaz", Position.Midfielder, 3, districtId);
        var mert = await CreatePlayerAsync("Mert", "Kaya", Position.Forward, 4, districtId);
        var can = await CreatePlayerAsync("Can", "Çelik", Position.Goalkeeper, 2, districtId);
        var emre = await CreatePlayerAsync("Emre", "Demir", Position.Defender, 5, districtId);
        var deniz = await CreatePlayerAsync("Deniz", "Ak", Position.Forward, 3, districtId);
        var venueId = await _graph.CreateVenueAsync(districtId);
        var matchId = await _graph.CreateOpenMatchAsync(ahmet, venueId);
        var otherMatchId = await _graph.CreateOpenMatchAsync(ahmet, venueId);

        var mertsApplication = await SendAsync(matchId, m => RequestPolicy.Apply(m, mert, [], TestClock.Now));
        var cansApplication = await SendAsync(matchId, m => RequestPolicy.Apply(m, can, [], TestClock.Now.AddMinutes(5)));
        var emresApplication = await SendAsync(matchId, m => RequestPolicy.Apply(m, emre, [], TestClock.Now.AddMinutes(1)));
        await CloseAsync(matchId, emresApplication, (m, r) => RequestPolicy.Withdraw(m, r, emre, TestClock.Now));   // kapandı
        // Davet (Dilim 10'dan beri listede): ayrı bir anda, yoksa sıra eşit CreatedAt'te rastgele Id'ye kalırdı.
        var denizsInvitation = await SendAsync(matchId, m => RequestPolicy.Invite(m, ahmet, deniz, [], 0, TestClock.Now.AddMinutes(3)));
        await SendAsync(otherMatchId, m => RequestPolicy.Apply(m, emre, [], TestClock.Now));                           // başka maç
        _commands.Clear();

        var list = await QueriesAsync(q => q.ListPendingApplicationsAsync(matchId, CancellationToken.None));

        Assert.Equal(
            [
                (mertsApplication, RequestType.Application, "Mert K.", Position.Forward, 4),
                (denizsInvitation, RequestType.Invitation, "Deniz A.", Position.Forward, 3),
                (cansApplication, RequestType.Application, "Can Ç.", Position.Goalkeeper, 2),
            ],
            list.Select(a => (a.RequestId, a.Type, a.PlayerDisplayName, a.Position, a.SkillLevel)));
        Assert.Equal(TestClock.Now, list[0].AppliedAt);

        var command = Assert.Single(_commands.Commands);
        Assert.All(command.Split("\"LastName\"").Skip(1), after => Assert.StartsWith(", 1, 1)", after));
        Assert.DoesNotContain("\"Email\"", command);
        Assert.DoesNotContain("\"PhoneNumber\"", command);
    }

    [Fact]
    public async Task Roster_OrganizerFirst_ThenByJoinTime_EveryoneAsNameInitial_InOneSqlCommand()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var ahmet = await CreatePlayerAsync("Ahmet", "Yılmaz", Position.Midfielder, 3, districtId);
        var mert = await CreatePlayerAsync("Mert", "Kaya", Position.Forward, 4, districtId);
        var can = await CreatePlayerAsync("Can", "Çelik", Position.Goalkeeper, 2, districtId);
        var matchId = await _graph.CreateOpenMatchAsync(ahmet, await _graph.CreateVenueAsync(districtId));

        // Can önce kabul edilir, Mert sonra: sıra Id'ye ya da ada değil, katılma anına göre.
        foreach (var (player, at) in new[] { (can, TestClock.Now.AddMinutes(1)), (mert, TestClock.Now.AddMinutes(2)) })
        {
            var requestId = await SendAsync(matchId, m => RequestPolicy.Apply(m, player, [], TestClock.Now));
            await CloseAsync(matchId, requestId, (m, r) => RequestPolicy.Accept(m, r, ahmet, at));
        }
        _commands.Clear();

        Halisaha.Application.Queries.Matches.MatchRosterResult? roster;
        using (var scope = _services.CreateScope())
        {
            roster = await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetRosterAsync(matchId, viewerId: mert, DateTimeOffset.UtcNow, CancellationToken.None);
        }

        Assert.NotNull(roster);
        Assert.Equal(
            [("Ahmet Y.", Position.Midfielder, true, false), ("Can Ç.", Position.Goalkeeper, false, false), ("Mert K.", Position.Forward, false, true)],
            roster.Players.Select(p => (p.DisplayName, p.Position, p.IsOrganizer, p.IsMe))); // isMe yalnızca isteyenin (Mert) satırında
        Assert.Equal(0, roster.ExternalPlayerCount);

        var command = Assert.Single(_commands.Commands);
        Assert.All(command.Split("\"LastName\"").Skip(1), after => Assert.StartsWith(", 1, 1)", after));
        Assert.DoesNotContain("\"Email\"", command);
        Assert.DoesNotContain("\"SkillLevel\"", command);
    }

    [Fact]
    public async Task Roster_OfAnUnknownMatch_IsNull()
    {
        using var scope = _services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetRosterAsync(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task OrganizerId_OfAMatch_OrNullWhenItDoesNotExist()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();

        Assert.Equal(scenario.OrganizerId, await QueriesAsync(q => q.GetOrganizerIdAsync(scenario.MatchId, CancellationToken.None)));
        Assert.Null(await QueriesAsync(q => q.GetOrganizerIdAsync(Guid.NewGuid(), CancellationToken.None)));
    }

    // ---- yardımcılar ----

    private async Task<T> QueriesAsync<T>(Func<IMatchRequestQueries, Task<T>> query)
    {
        using var scope = _services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<IMatchRequestQueries>());
    }

    private async Task<Guid> SendAsync(Guid matchId, Func<Match, MatchRequest> send)
    {
        var id = Guid.Empty;
        await InTransactionAsync(async (matches, requests, ct) =>
        {
            var request = send((await matches.GetForUpdateAsync(matchId, ct))!);
            requests.Add(request);
            id = request.Id;
        });
        return id;
    }

    private Task CloseAsync(Guid matchId, Guid requestId, Action<Match, MatchRequest> close) =>
        InTransactionAsync(async (matches, requests, ct) =>
            close((await matches.GetForUpdateAsync(matchId, ct))!, (await requests.GetAsync(requestId, matchId, ct))!));

    private async Task InTransactionAsync(Func<IMatchRepository, IMatchRequestRepository, CancellationToken, Task> work)
    {
        using var scope = _services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.ExecuteInTransactionAsync(ct => work(
            scope.ServiceProvider.GetRequiredService<IMatchRepository>(),
            scope.ServiceProvider.GetRequiredService<IMatchRequestRepository>(), ct), CancellationToken.None);
    }

    private async Task<Guid> CreatePlayerAsync(string firstName, string lastName, Position position, int skillLevel, int districtId)
    {
        var userId = Guid.NewGuid();
        var email = $"{userId:N}@test.local";
        await using var context = fixture.CreateContext();
        context.Users.Add(new ApplicationUser
        {
            Id = userId,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            CreatedAt = TestClock.Now,
        });
        context.PlayerProfiles.Add(new PlayerProfile(userId, position, districtId));
        await context.SaveChangesAsync();
        // Test verisi: seviye doğrudan kolona (üretimde yalnızca profil soruları yazar, Dilim 22).
        await context.PlayerProfiles.Where(p => p.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(p => p.SkillLevel, skillLevel));
        return userId;
    }
}
