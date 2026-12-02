using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Maç oluşturmanın kalıcılık tarafı (Dilim 7), uygulamanın kendi DI'ıyla: <see cref="IMatchRepository.Add"/> +
/// UnitOfWork maçı organizatör katılımıyla birlikte yazar; <see cref="IUserQueries.HasPlayerProfileAsync"/> oyuncuyu
/// admin'den ayırır; yerel saatle verilen başlangıç UTC olarak saklanır.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchCreationPersistenceTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture);
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task Add_ThenCommit_WritesTheMatchAndTheOrganizersParticipation()
    {
        var (organizerId, venueId) = await OrganizerAndVenueAsync();
        var match = Match.Create(organizerId, venueId, MatchType.Mixed, TestClock.StartsAt, 10, 2, "Kramponsuz gelmeyin.", TestClock.Now);

        await AddAsync(match);

        await using var context = fixture.CreateContext();
        var stored = await GraphBuilder.LoadMatchWithRosterAsync(context, match.Id);
        Assert.Equal((organizerId, venueId, 10, 2), (stored.OrganizerUserId, stored.VenueId, stored.Capacity, stored.ExternalPlayerCount));
        Assert.Equal("Kramponsuz gelmeyin.", stored.Description);
        Assert.Equal(organizerId, Assert.Single(stored.Participations).PlayerId);
    }

    [Fact]
    public async Task StartsAtGivenInIstanbulTime_IsStoredAndReadBackAsTheSameInstantInUtc()
    {
        var (organizerId, venueId) = await OrganizerAndVenueAsync();
        var istanbul = new DateTimeOffset(2026, 11, 3, 20, 0, 0, TimeSpan.FromHours(3));
        var match = Match.Create(organizerId, venueId, MatchType.Mixed, istanbul, 10, 0, null, TestClock.Now);

        // Domain UTC'ye çevirmeseydi Npgsql saat farkı sıfır olmayan değeri timestamptz'e yazmayı reddederdi.
        await AddAsync(match);

        await using var context = fixture.CreateContext();
        var startsAt = await context.Matches.Where(m => m.Id == match.Id).Select(m => m.StartsAt).SingleAsync();
        Assert.Equal(istanbul, startsAt); // aynı an
        Assert.Equal(TimeSpan.Zero, startsAt.Offset);
    }

    [Fact]
    public async Task HasPlayerProfile_IsTrueForAPlayer_FalseForAUserWithoutProfile()
    {
        var playerId = await _graph.CreatePlayerAsync(await _graph.CreateDistrictAsync());
        var adminLike = Guid.NewGuid(); // profili olmayan kullanıcıyla aynı sonuç: profil satırı yok

        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserQueries>();
        Assert.True(await users.HasPlayerProfileAsync(playerId, CancellationToken.None));
        Assert.False(await users.HasPlayerProfileAsync(adminLike, CancellationToken.None));
    }

    private async Task<(Guid OrganizerId, int VenueId)> OrganizerAndVenueAsync()
    {
        var districtId = await _graph.CreateDistrictAsync();
        return (await _graph.CreatePlayerAsync(districtId), await _graph.CreateVenueAsync(districtId));
    }

    private async Task AddAsync(Match match)
    {
        await using var scope = _services.CreateAsyncScope();
        var matches = scope.ServiceProvider.GetRequiredService<IMatchRepository>();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            matches.Add(match);
            return Task.CompletedTask;
        }, CancellationToken.None);
    }
}
