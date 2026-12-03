using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary><see cref="IMatchQueries.GetAttendanceAsync"/> gerçek PostgreSQL'de: tek SQL, organizatör başta, "Ad S.", saklanan yoklama.</summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchAttendanceQueriesTests(PostgresFixture fixture) : IAsyncLifetime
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
    public async Task CompletedMatch_ReturnsEveryPlayer_OrganizerFirst_WithTheStoredAttendance_InOneCommand()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();
        _commands.Clear();

        var snapshot = await GetAsync(scenario.MatchId);

        Assert.Single(_commands.Commands);
        Assert.NotNull(snapshot);
        Assert.Equal((scenario.OrganizerId, MatchStatus.Completed, TestClock.CompletedAt), (snapshot.OrganizerUserId, snapshot.Status, snapshot.CompletedAt));
        Assert.Equal(
            [(scenario.OrganizerId, true, Attendance.Present), (scenario.PlayerId, false, Attendance.Present)],
            snapshot.Players.Select(p => (p.PlayerId, p.IsOrganizer, p.Attendance)));
        Assert.All(snapshot.Players, p => Assert.Matches(@"^\S+ \S\.$", p.DisplayName)); // "Ad S.": tam soyadı yok
    }

    [Fact]
    public async Task TheOrganizerComesFirst_EvenWhenAPlayerJoinedAtTheSameMomentWithASmallerId()
    {
        // Katılma anları eşit ve oyuncunun Id'si küçük: "organizatör başta" kuralı olmasa sıra Id'ye kalır, oyuncu öne geçer.
        var districtId = await _graph.CreateDistrictAsync();
        var organizerId = await CreateUserAsync(Guid.Parse("ffffffff-0000-4000-8000-000000000000"), districtId);
        var playerId = await CreateUserAsync(Guid.Parse("00000000-0000-4000-8000-000000000001"), districtId);
        var match = Match.Create(organizerId, await _graph.CreateVenueAsync(districtId), MatchType.Mixed, TestClock.StartsAt, 14, 0, null, TestClock.Now);
        var request = RequestPolicy.Apply(match, playerId, [], TestClock.Now);
        RequestPolicy.Accept(match, request, organizerId, TestClock.Now);
        await using (var context = fixture.CreateContext())
        {
            context.Matches.Add(match);
            context.MatchRequests.Add(request);
            await context.SaveChangesAsync();
        }

        var snapshot = await GetAsync(match.Id);

        Assert.Equal([organizerId, playerId], snapshot!.Players.Select(p => p.PlayerId));
    }

    [Fact]
    public async Task OpenMatch_HasNoCompletionTime_AndEveryoneIsNotRecorded()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();

        var snapshot = await GetAsync(scenario.MatchId);

        Assert.Equal((MatchStatus.Open, (DateTimeOffset?)null), (snapshot!.Status, snapshot.CompletedAt));
        Assert.All(snapshot.Players, p => Assert.Equal(Attendance.NotRecorded, p.Attendance));
    }

    [Fact]
    public async Task UnknownMatch_IsNull()
    {
        Assert.Null(await GetAsync(Guid.NewGuid()));
    }

    private async Task<Guid> CreateUserAsync(Guid userId, int districtId)
    {
        var email = $"{userId:N}@test.local";
        await using var context = fixture.CreateContext();
        context.Users.Add(new ApplicationUser
        {
            Id = userId,
            FirstName = "Test",
            LastName = "Oyuncu",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            CreatedAt = TestClock.Now,
        });
        context.PlayerProfiles.Add(new PlayerProfile(userId, Position.Forward, skillLevel: 3, districtId));
        await context.SaveChangesAsync();
        return userId;
    }

    private async Task<MatchAttendanceSnapshot?> GetAsync(Guid matchId)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetAttendanceAsync(matchId, CancellationToken.None);
    }
}
