using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// <see cref="IMatchQueries.GetAsync"/> gerçek PostgreSQL'de: tek SQL komutu, organizatörün "Ahmet Y." hâli SQL'de,
/// kadro sayısı alt sorguyla; iptal, tamamlanmış maç ve pasif saha da okunur.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchQueriesTests(PostgresFixture fixture) : IAsyncLifetime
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
    public async Task Get_ReturnsTheStoredFacts_WithTheVenueAndItsLocation()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var venueId = await _graph.CreateVenueAsync(districtId);
        var organizerId = await CreateUserAsync("Ahmet", "Yılmaz", districtId);
        var match = Match.Create(organizerId, venueId, MatchType.WithOpponent, TestClock.StartsAt, 14, 3, "Kramponsuz gelmeyin.", TestClock.Now);
        await SaveAsync(match);

        var snapshot = await GetAsync(match.Id);

        Assert.NotNull(snapshot);
        Assert.Equal(
            (MatchType.WithOpponent, MatchStatus.Open, TestClock.StartsAt, 14, 3, 1, "Kramponsuz gelmeyin."),
            (snapshot.Type, snapshot.Status, snapshot.StartsAt, snapshot.Capacity, snapshot.ExternalPlayerCount, snapshot.RosterCount, snapshot.Description));
        Assert.Equal("Ahmet Y.", snapshot.OrganizerDisplayName);
        Assert.Equal((venueId, "Test Saha", true, districtId), (snapshot.Venue.Id, snapshot.Venue.Name, snapshot.Venue.IsActive, snapshot.Venue.District.Id));
        Assert.False(string.IsNullOrEmpty(snapshot.Venue.Province.Name));
    }

    [Fact]
    public async Task OrganizerName_KeepsOnlyTheFirstLetterOfTheSurname_EvenATurkishOne()
    {
        var districtId = await _graph.CreateDistrictAsync();
        var organizerId = await CreateUserAsync("Şükrü", "Çelik", districtId);
        var matchId = await _graph.CreateOpenMatchAsync(organizerId, await _graph.CreateVenueAsync(districtId));

        Assert.Equal("Şükrü Ç.", (await GetAsync(matchId))!.OrganizerDisplayName);
    }

    [Fact]
    public async Task Query_IsExactlyOneSqlCommand_AndNeverReadsTheFullSurnameOrContactColumns()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        _commands.Clear(); // kurulumun komutları sayılmaz

        await GetAsync(scenario.MatchId);

        var command = Assert.Single(_commands.Commands);
        Assert.Contains("\"AspNetUsers\"", command);
        Assert.Contains("\"Venues\"", command);
        Assert.Contains("\"Provinces\"", command);
        Assert.Contains("\"MatchParticipations\"", command); // kadro sayısı alt sorgu, kadro yüklenmiyor
        // Soyadı yalnızca substring içinde geçer: SQL tam soyadını değil, ilk harfini döndürür.
        Assert.Contains("substring(", command);
        Assert.All(
            command.Split("\"LastName\"").Skip(1),
            after => Assert.StartsWith(", 1, 1)", after));
        Assert.DoesNotContain("\"Email\"", command);
        Assert.DoesNotContain("\"PhoneNumber\"", command);
        Assert.DoesNotContain("\"PasswordHash\"", command);
    }

    [Fact]
    public async Task CompletedMatch_IsReturned_WithItsWholeRosterCounted()
    {
        var scenario = await _graph.CreateCompletedMatchWithPresentPlayerAsync();

        var snapshot = await GetAsync(scenario.MatchId);

        Assert.Equal((MatchStatus.Completed, 2), (snapshot!.Status, snapshot.RosterCount));
    }

    [Fact]
    public async Task CancelledMatch_OnAnInactiveVenue_IsStillReturned()
    {
        var scenario = await _graph.CreateOpenMatchWithOutsiderAsync();
        await using (var context = fixture.CreateContext())
        {
            var match = await GraphBuilder.LoadMatchWithRosterAsync(context, scenario.MatchId);
            match.Cancel(scenario.OrganizerId, TestClock.Now);
            (await context.Venues.SingleAsync(v => v.Id == match.VenueId)).Deactivate();
            await context.SaveChangesAsync();
        }

        var snapshot = await GetAsync(scenario.MatchId);

        Assert.Equal((MatchStatus.Cancelled, false), (snapshot!.Status, snapshot.Venue.IsActive));
    }

    [Fact]
    public async Task UnknownMatch_IsNull()
    {
        Assert.Null(await GetAsync(Guid.NewGuid()));
    }

    private async Task<MatchSnapshot?> GetAsync(Guid matchId)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetAsync(matchId, viewerId: Guid.NewGuid(), CancellationToken.None);
    }

    private async Task SaveAsync(Match match)
    {
        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        await context.SaveChangesAsync();
    }

    private async Task<Guid> CreateUserAsync(string firstName, string lastName, int districtId)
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
        context.PlayerProfiles.Add(new PlayerProfile(userId, Position.Forward, skillLevel: 3, districtId));
        await context.SaveChangesAsync();
        return userId;
    }
}
